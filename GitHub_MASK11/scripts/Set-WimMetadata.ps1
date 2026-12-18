param(
    [Parameter(Mandatory=$true)]
    [string]$WimPath,
    [Parameter(Mandatory=$true)]
    [int]$ImageIndex,
    [Parameter(Mandatory=$true)]
    [string]$Name,
    [string]$Description = $Name,
    [string]$DisplayName = $Name,
    [string]$DisplayDescription = $Description
)

$ErrorActionPreference = 'Stop'

$cs = @"
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;

public static class WimXmlUpdater
{
    private const uint WIM_GENERIC_READ  = 0x80000000;
    private const uint WIM_GENERIC_WRITE = 0x40000000;
    private const uint WIM_OPEN_EXISTING = 3;

    [DllImport("wimgapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr WIMCreateFile(string pszWimPath, uint dwDesiredAccess, uint dwCreationDisposition, uint dwFlagsAndAttributes, uint dwCompressionType, out uint pdwCreationResult);

    [DllImport("wimgapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool WIMSetTemporaryPath(IntPtr hWim, string pszPath);

    [DllImport("wimgapi.dll", SetLastError = true)]
    private static extern IntPtr WIMLoadImage(IntPtr hWim, uint dwImageIndex);

    [DllImport("wimgapi.dll", SetLastError = true)]
    private static extern bool WIMGetImageInformation(IntPtr hImage, out IntPtr ppvImageInfo, out uint pcbImageInfo);

    [DllImport("wimgapi.dll", SetLastError = true)]
    private static extern bool WIMSetImageInformation(IntPtr hImage, byte[] pvImageInfo, uint cbImageInfo);

    [DllImport("wimgapi.dll", SetLastError = true)]
    private static extern bool WIMCloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr hMem);

    private static string ReplaceTag(string xml, string tag, string value, bool insertIfMissing)
    {
        string escaped = SecurityElement.Escape(value);
        string pattern = "<" + tag + ">.*?</" + tag + ">";
        if (Regex.IsMatch(xml, pattern, RegexOptions.Singleline))
        {
            return Regex.Replace(xml, pattern, "<" + tag + ">" + escaped + "</" + tag + ">", RegexOptions.Singleline);
        }
        if (insertIfMissing)
        {
            int closeIdx = xml.LastIndexOf("</IMAGE>", StringComparison.OrdinalIgnoreCase);
            if (closeIdx > 0)
            {
                return xml.Insert(closeIdx, "  <" + tag + ">" + escaped + "</" + tag + ">\r\n");
            }
        }
        return xml;
    }

    public static void UpdateMetadata(string wimPath, uint index, string name, string desc, string displayName, string displayDesc)
    {
        var attrs = File.GetAttributes(wimPath);
        if ((attrs & FileAttributes.ReadOnly) != 0)
            File.SetAttributes(wimPath, attrs & ~FileAttributes.ReadOnly);

        uint res;
        IntPtr hWim = WIMCreateFile(wimPath, WIM_GENERIC_READ | WIM_GENERIC_WRITE, WIM_OPEN_EXISTING, 0, 0, out res);
        if (hWim == IntPtr.Zero) throw new Exception("WIMCreateFile(RW) failed: " + Marshal.GetLastWin32Error());
        try
        {
            if (!WIMSetTemporaryPath(hWim, Path.GetTempPath()))
                throw new Exception("WIMSetTemporaryPath failed: " + Marshal.GetLastWin32Error());

            IntPtr hImg = WIMLoadImage(hWim, index);
            if (hImg == IntPtr.Zero) throw new Exception("WIMLoadImage failed: " + Marshal.GetLastWin32Error());
            try
            {
                IntPtr pInfo;
                uint cb;
                if (!WIMGetImageInformation(hImg, out pInfo, out cb))
                    throw new Exception("WIMGetImageInformation failed: " + Marshal.GetLastWin32Error());

                string xml;
                try { xml = Marshal.PtrToStringUni(pInfo, (int)(cb / 2)); }
                finally { LocalFree(pInfo); }

                xml = ReplaceTag(xml, "NAME", name, true);
                xml = ReplaceTag(xml, "DESCRIPTION", desc, true);
                if (!string.IsNullOrEmpty(displayName))
                    xml = ReplaceTag(xml, "DISPLAYNAME", displayName, false);
                if (!string.IsNullOrEmpty(displayDesc))
                    xml = ReplaceTag(xml, "DISPLAYDESCRIPTION", displayDesc, false);

                byte[] bytes = Encoding.Unicode.GetBytes(xml);
                if (!WIMSetImageInformation(hImg, bytes, (uint)bytes.Length))
                    throw new Exception("WIMSetImageInformation failed: " + Marshal.GetLastWin32Error());
            }
            finally { WIMCloseHandle(hImg); }
        }
        finally { WIMCloseHandle(hWim); }
    }
}
"@

if (-not ([System.Management.Automation.PSTypeName]'WimXmlUpdater').Type) {
    Add-Type -TypeDefinition $cs -Language CSharp
}

[WimXmlUpdater]::UpdateMetadata($WimPath, [uint32]$ImageIndex, $Name, $Description, $DisplayName, $DisplayDescription)
Write-Output "Updated WIM metadata: $(Split-Path $WimPath -Leaf) [Index $ImageIndex] -> '$Name' (Display: '$DisplayName')"
