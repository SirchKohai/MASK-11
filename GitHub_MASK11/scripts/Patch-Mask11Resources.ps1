param(
    [Parameter(Mandatory=$true)]
    [string]$TargetRoot,
    [string]$CustomAssetsRoot = 'C:\Project MASK\02_Custom_Assets',
    [string]$BrandName = 'MASK 11',
    [switch]$IsIsoSources
)

$ErrorActionPreference = 'Stop'

$csCode = @"
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

public static class Mask11PeResourceEditor
{
    [DllImport("imagehlp.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern uint MapFileAndCheckSumW(string Filename, out uint HeaderSum, out uint CheckSum);

    // =========================================================================
    // 1. PE .rsrc Tree Data Structures (supports PE32 0x10B & PE32+ 0x20B,
    //    including MUI / LN files that kernel32!UpdateResource rejects with err 50)
    // =========================================================================
    private class ResKey : IComparable<ResKey>
    {
        public string Name; // non-null => named entry
        public uint Id;     // used when Name == null
        public bool IsNamed { get { return Name != null; } }

        public int CompareTo(ResKey other)
        {
            if (IsNamed && !other.IsNamed) return -1;
            if (!IsNamed && other.IsNamed) return 1;
            if (IsNamed) return string.Compare(Name, other.Name, StringComparison.OrdinalIgnoreCase);
            return Id.CompareTo(other.Id);
        }

        public bool Matches(string typeName, uint typeId, bool byName)
        {
            if (byName) return IsNamed && string.Equals(Name, typeName, StringComparison.OrdinalIgnoreCase);
            return !IsNamed && Id == typeId;
        }
    }

    private class ResLeaf
    {
        public ResKey LangKey;
        public byte[] Data;
        public uint CodePage;
        public uint Reserved;
    }

    private class ResNameNode
    {
        public ResKey NameKey;
        public List<ResLeaf> Langs = new List<ResLeaf>();
    }

    private class ResTypeNode
    {
        public ResKey TypeKey;
        public List<ResNameNode> Names = new List<ResNameNode>();
    }

    private class PeSection
    {
        public int HeaderOffset;
        public string Name;
        public uint VirtualSize;
        public uint VirtualAddress;
        public uint SizeOfRawData;
        public uint PointerToRawData;
        public uint Characteristics;
    }

    private class PeFile
    {
        public byte[] Bytes;
        public int PeOffset;
        public ushort NumberOfSections;
        public ushort OptHeaderSize;
        public int OptHeaderOffset;
        public bool IsPe64;
        public uint SectionAlignment;
        public uint FileAlignment;
        public int DataDirOffset;
        public uint RsrcRva;
        public uint RsrcSize;
        public uint CertOffset;
        public uint CertSize;
        public List<PeSection> Sections = new List<PeSection>();
        public int RsrcSecIndex = -1;
        public List<ResTypeNode> ResourceTree = new List<ResTypeNode>();
    }

    private static uint AlignUp(uint val, uint align)
    {
        if (align == 0) return val;
        uint rem = val % align;
        return rem == 0 ? val : val + (align - rem);
    }

    private static int RvaToFileOffset(PeFile pe, uint rva)
    {
        foreach (var s in pe.Sections)
        {
            uint span = Math.Max(s.VirtualSize, s.SizeOfRawData);
            if (rva >= s.VirtualAddress && rva < s.VirtualAddress + span)
            {
                return (int)(s.PointerToRawData + (rva - s.VirtualAddress));
            }
        }
        return -1;
    }

    private static ResKey ReadResKey(byte[] buf, int rsrcBaseOff, uint nameOrId)
    {
        if ((nameOrId & 0x80000000u) != 0)
        {
            int strOff = rsrcBaseOff + (int)(nameOrId & 0x7FFFFFFFu);
            ushort charLen = BitConverter.ToUInt16(buf, strOff);
            string s = Encoding.Unicode.GetString(buf, strOff + 2, charLen * 2);
            return new ResKey { Name = s };
        }
        return new ResKey { Id = nameOrId & 0xFFFFu };
    }

    private static PeFile LoadPe(string path)
    {
        var pe = new PeFile();
        pe.Bytes = File.ReadAllBytes(path);
        byte[] b = pe.Bytes;
        if (b.Length < 0x100 || b[0] != 0x4D || b[1] != 0x5A) throw new InvalidDataException("Not a PE file");
        pe.PeOffset = BitConverter.ToInt32(b, 0x3C);
        if (BitConverter.ToUInt32(b, pe.PeOffset) != 0x00004550u) throw new InvalidDataException("Invalid PE signature");

        pe.NumberOfSections = BitConverter.ToUInt16(b, pe.PeOffset + 6);
        pe.OptHeaderSize = BitConverter.ToUInt16(b, pe.PeOffset + 20);
        pe.OptHeaderOffset = pe.PeOffset + 24;
        ushort magic = BitConverter.ToUInt16(b, pe.OptHeaderOffset);
        if (magic == 0x10B) pe.IsPe64 = false;
        else if (magic == 0x20B) pe.IsPe64 = true;
        else throw new InvalidDataException("Unsupported PE magic: 0x" + magic.ToString("X"));

        pe.SectionAlignment = BitConverter.ToUInt32(b, pe.OptHeaderOffset + 32);
        pe.FileAlignment = BitConverter.ToUInt32(b, pe.OptHeaderOffset + 36);
        pe.DataDirOffset = pe.OptHeaderOffset + (pe.IsPe64 ? 112 : 96);

        pe.RsrcRva = BitConverter.ToUInt32(b, pe.DataDirOffset + 2 * 8);
        pe.RsrcSize = BitConverter.ToUInt32(b, pe.DataDirOffset + 2 * 8 + 4);
        pe.CertOffset = BitConverter.ToUInt32(b, pe.DataDirOffset + 4 * 8);
        pe.CertSize = BitConverter.ToUInt32(b, pe.DataDirOffset + 4 * 8 + 4);

        int secTableOff = pe.OptHeaderOffset + pe.OptHeaderSize;
        for (int i = 0; i < pe.NumberOfSections; i++)
        {
            int o = secTableOff + i * 40;
            var sec = new PeSection
            {
                HeaderOffset = o,
                Name = Encoding.ASCII.GetString(b, o, 8).TrimEnd('\0'),
                VirtualSize = BitConverter.ToUInt32(b, o + 8),
                VirtualAddress = BitConverter.ToUInt32(b, o + 12),
                SizeOfRawData = BitConverter.ToUInt32(b, o + 16),
                PointerToRawData = BitConverter.ToUInt32(b, o + 20),
                Characteristics = BitConverter.ToUInt32(b, o + 36)
            };
            pe.Sections.Add(sec);
            if (pe.RsrcRva != 0 && pe.RsrcRva >= sec.VirtualAddress && pe.RsrcRva < sec.VirtualAddress + Math.Max(sec.VirtualSize, sec.SizeOfRawData))
            {
                pe.RsrcSecIndex = i;
            }
        }

        if (pe.RsrcRva == 0 || pe.RsrcSecIndex < 0) return pe;

        int rsrcBase = RvaToFileOffset(pe, pe.RsrcRva);
        if (rsrcBase < 0) throw new InvalidDataException("Cannot locate .rsrc raw offset");

        // Parse 3-level resource directory tree: Type -> Name -> Lang -> DataEntry
        ushort tNamed = BitConverter.ToUInt16(b, rsrcBase + 12);
        ushort tIds = BitConverter.ToUInt16(b, rsrcBase + 14);
        int tCount = tNamed + tIds;

        for (int ti = 0; ti < tCount; ti++)
        {
            int teOff = rsrcBase + 16 + ti * 8;
            uint tNameOrId = BitConverter.ToUInt32(b, teOff);
            uint tSub = BitConverter.ToUInt32(b, teOff + 4);
            if ((tSub & 0x80000000u) == 0) continue;

            var typeNode = new ResTypeNode { TypeKey = ReadResKey(b, rsrcBase, tNameOrId) };
            int nameDirOff = rsrcBase + (int)(tSub & 0x7FFFFFFFu);
            int nCount = BitConverter.ToUInt16(b, nameDirOff + 12) + BitConverter.ToUInt16(b, nameDirOff + 14);

            for (int ni = 0; ni < nCount; ni++)
            {
                int neOff = nameDirOff + 16 + ni * 8;
                uint nNameOrId = BitConverter.ToUInt32(b, neOff);
                uint nSub = BitConverter.ToUInt32(b, neOff + 4);
                if ((nSub & 0x80000000u) == 0) continue;

                var nameNode = new ResNameNode { NameKey = ReadResKey(b, rsrcBase, nNameOrId) };
                int langDirOff = rsrcBase + (int)(nSub & 0x7FFFFFFFu);
                int lCount = BitConverter.ToUInt16(b, langDirOff + 12) + BitConverter.ToUInt16(b, langDirOff + 14);

                for (int li = 0; li < lCount; li++)
                {
                    int leOff = langDirOff + 16 + li * 8;
                    uint lNameOrId = BitConverter.ToUInt32(b, leOff);
                    uint lDataOff = BitConverter.ToUInt32(b, leOff + 4);
                    if ((lDataOff & 0x80000000u) != 0) continue;

                    int dataEntOff = rsrcBase + (int)lDataOff;
                    uint dataRva = BitConverter.ToUInt32(b, dataEntOff);
                    uint dataSize = BitConverter.ToUInt32(b, dataEntOff + 4);
                    uint codePage = BitConverter.ToUInt32(b, dataEntOff + 8);
                    uint reserved = BitConverter.ToUInt32(b, dataEntOff + 12);

                    int dataFileOff = RvaToFileOffset(pe, dataRva);
                    if (dataFileOff < 0 || dataFileOff + (int)dataSize > b.Length)
                        throw new InvalidDataException("Resource data out of bounds");

                    byte[] data = new byte[dataSize];
                    Array.Copy(b, dataFileOff, data, 0, (int)dataSize);
                    nameNode.Langs.Add(new ResLeaf
                    {
                        LangKey = ReadResKey(b, rsrcBase, lNameOrId),
                        Data = data,
                        CodePage = codePage,
                        Reserved = reserved
                    });
                }
                typeNode.Names.Add(nameNode);
            }
            pe.ResourceTree.Add(typeNode);
        }

        return pe;
    }

    private static byte[] SerializeRsrcSection(List<ResTypeNode> tree, uint sectionBaseRva)
    {
        // Sort every directory level per PE/COFF spec: Named (case-insensitive asc) then ID (numeric asc)
        tree.Sort((a, b) => a.TypeKey.CompareTo(b.TypeKey));
        foreach (var t in tree)
        {
            t.Names.Sort((a, b) => a.NameKey.CompareTo(b.NameKey));
            foreach (var n in t.Names)
                n.Langs.Sort((a, b) => a.LangKey.CompareTo(b.LangKey));
        }

        // Layout order inside .rsrc:
        // [1] Root Type dir
        // [2] All Name dirs
        // [3] All Lang dirs
        // [4] All IMAGE_RESOURCE_DATA_ENTRY structs
        // [5] All Unicode string table entries (2-byte aligned, then padded to 4)
        // [6] All resource Data blobs (4-byte aligned)

        uint cur = 0;
        uint rootDirOff = cur;
        cur += (uint)(16 + tree.Count * 8);

        var nameDirOffs = new Dictionary<ResTypeNode, uint>();
        foreach (var t in tree)
        {
            nameDirOffs[t] = cur;
            cur += (uint)(16 + t.Names.Count * 8);
        }

        var langDirOffs = new Dictionary<ResNameNode, uint>();
        foreach (var t in tree)
        {
            foreach (var n in t.Names)
            {
                langDirOffs[n] = cur;
                cur += (uint)(16 + n.Langs.Count * 8);
            }
        }

        var dataEntOffs = new Dictionary<ResLeaf, uint>();
        foreach (var t in tree)
        {
            foreach (var n in t.Names)
            {
                foreach (var l in n.Langs)
                {
                    dataEntOffs[l] = cur;
                    cur += 16;
                }
            }
        }

        // Deduplicated Unicode strings table
        var strOffs = new Dictionary<string, uint>(StringComparer.Ordinal);
        var strOrder = new List<string>();
        Action<ResKey> regStr = (k) => {
            if (k.IsNamed && !strOffs.ContainsKey(k.Name))
            {
                strOffs[k.Name] = cur;
                strOrder.Add(k.Name);
                cur += (uint)(2 + k.Name.Length * 2);
            }
        };
        foreach (var t in tree)
        {
            regStr(t.TypeKey);
            foreach (var n in t.Names)
            {
                regStr(n.NameKey);
                foreach (var l in n.Langs) regStr(l.LangKey);
            }
        }
        cur = AlignUp(cur, 4);

        var dataBlobOffs = new Dictionary<ResLeaf, uint>();
        foreach (var t in tree)
        {
            foreach (var n in t.Names)
            {
                foreach (var l in n.Langs)
                {
                    cur = AlignUp(cur, 4);
                    dataBlobOffs[l] = cur;
                    cur += (uint)l.Data.Length;
                }
            }
        }

        uint totalLen = cur;
        byte[] outBuf = new byte[totalLen];
        using (var ms = new MemoryStream(outBuf))
        using (var bw = new BinaryWriter(ms))
        {
            Func<ResKey, uint> encKey = (k) => k.IsNamed ? (0x80000000u | strOffs[k.Name]) : k.Id;

            // [1] Root Type dir
            ms.Position = rootDirOff;
            ushort rootNamed = 0, rootId = 0;
            foreach (var t in tree) { if (t.TypeKey.IsNamed) rootNamed++; else rootId++; }
            bw.Write((uint)0); bw.Write((uint)0); bw.Write((ushort)0); bw.Write((ushort)0);
            bw.Write(rootNamed); bw.Write(rootId);
            foreach (var t in tree)
            {
                bw.Write(encKey(t.TypeKey));
                bw.Write(0x80000000u | nameDirOffs[t]);
            }

            // [2] Name dirs
            foreach (var t in tree)
            {
                ms.Position = nameDirOffs[t];
                ushort nn = 0, ni = 0;
                foreach (var n in t.Names) { if (n.NameKey.IsNamed) nn++; else ni++; }
                bw.Write((uint)0); bw.Write((uint)0); bw.Write((ushort)0); bw.Write((ushort)0);
                bw.Write(nn); bw.Write(ni);
                foreach (var n in t.Names)
                {
                    bw.Write(encKey(n.NameKey));
                    bw.Write(0x80000000u | langDirOffs[n]);
                }
            }

            // [3] Lang dirs
            foreach (var t in tree)
            {
                foreach (var n in t.Names)
                {
                    ms.Position = langDirOffs[n];
                    ushort ln = 0, li = 0;
                    foreach (var l in n.Langs) { if (l.LangKey.IsNamed) ln++; else li++; }
                    bw.Write((uint)0); bw.Write((uint)0); bw.Write((ushort)0); bw.Write((ushort)0);
                    bw.Write(ln); bw.Write(li);
                    foreach (var l in n.Langs)
                    {
                        bw.Write(encKey(l.LangKey));
                        bw.Write(dataEntOffs[l]);
                    }
                }
            }

            // [4] Data entries
            foreach (var t in tree)
            {
                foreach (var n in t.Names)
                {
                    foreach (var l in n.Langs)
                    {
                        ms.Position = dataEntOffs[l];
                        bw.Write(sectionBaseRva + dataBlobOffs[l]); // RVA from ImageBase!
                        bw.Write((uint)l.Data.Length);
                        bw.Write(l.CodePage);
                        bw.Write(l.Reserved);
                    }
                }
            }

            // [5] Strings
            foreach (var s in strOrder)
            {
                ms.Position = strOffs[s];
                bw.Write((ushort)s.Length);
                bw.Write(Encoding.Unicode.GetBytes(s));
            }

            // [6] Data blobs
            foreach (var t in tree)
            {
                foreach (var n in t.Names)
                {
                    foreach (var l in n.Langs)
                    {
                        ms.Position = dataBlobOffs[l];
                        bw.Write(l.Data);
                    }
                }
            }
        }
        return outBuf;
    }

    private static void SavePeWithRebuiltRsrc(PeFile pe, string path)
    {
        // Strip trailing Authenticode signature if present (modifying resources invalidates old signature)
        int baseLen = pe.Bytes.Length;
        if (pe.CertOffset != 0 && pe.CertSize != 0 && pe.CertOffset + pe.CertSize <= (uint)baseLen)
        {
            // Only strip if cert is at the end of the file (standard Authenticode overlay)
            if (pe.CertOffset + pe.CertSize == (uint)baseLen)
                baseLen = (int)pe.CertOffset;
        }

        bool rsrcIsLast = (pe.RsrcSecIndex == pe.Sections.Count - 1);
        byte[] finalPe;

        if (rsrcIsLast)
        {
            PeSection rsrcSec = pe.Sections[pe.RsrcSecIndex];
            byte[] newRsrc = SerializeRsrcSection(pe.ResourceTree, rsrcSec.VirtualAddress);
            uint newVSize = (uint)newRsrc.Length;
            uint newRawSize = AlignUp(newVSize, pe.FileAlignment);
            int newFileLen = (int)(rsrcSec.PointerToRawData + newRawSize);

            finalPe = new byte[newFileLen];
            Array.Copy(pe.Bytes, 0, finalPe, 0, (int)rsrcSec.PointerToRawData);
            Array.Copy(newRsrc, 0, finalPe, (int)rsrcSec.PointerToRawData, newRsrc.Length);

            // Update .rsrc section header
            Array.Copy(BitConverter.GetBytes(newVSize), 0, finalPe, rsrcSec.HeaderOffset + 8, 4);
            Array.Copy(BitConverter.GetBytes(newRawSize), 0, finalPe, rsrcSec.HeaderOffset + 16, 4);

            // Update Resource DataDirectory[2]
            Array.Copy(BitConverter.GetBytes(rsrcSec.VirtualAddress), 0, finalPe, pe.DataDirOffset + 2 * 8, 4);
            Array.Copy(BitConverter.GetBytes(newVSize), 0, finalPe, pe.DataDirOffset + 2 * 8 + 4, 4);

            // Clear Certificate DataDirectory[4]
            Array.Clear(finalPe, pe.DataDirOffset + 4 * 8, 8);

            // Update SizeOfImage
            uint newSizeOfImage = AlignUp(rsrcSec.VirtualAddress + newVSize, pe.SectionAlignment);
            Array.Copy(BitConverter.GetBytes(newSizeOfImage), 0, finalPe, pe.OptHeaderOffset + 56, 4);
        }
        else
        {
            // Append a clean new .rsrc section after the last section so NO existing section RVAs or .reloc shift!
            int secTableOff = pe.OptHeaderOffset + pe.OptHeaderSize;
            int newSecHdrOff = secTableOff + pe.NumberOfSections * 40;
            uint firstRaw = pe.Sections[0].PointerToRawData;
            if (newSecHdrOff + 40 > firstRaw)
                throw new InvalidOperationException("Insufficient PE header slack to append new .rsrc section");

            PeSection lastSec = pe.Sections[pe.Sections.Count - 1];
            uint newVA = AlignUp(lastSec.VirtualAddress + Math.Max(lastSec.VirtualSize, lastSec.SizeOfRawData), pe.SectionAlignment);
            uint newRawPtr = AlignUp((uint)baseLen, pe.FileAlignment);

            byte[] newRsrc = SerializeRsrcSection(pe.ResourceTree, newVA);
            uint newVSize = (uint)newRsrc.Length;
            uint newRawSize = AlignUp(newVSize, pe.FileAlignment);

            finalPe = new byte[newRawPtr + newRawSize];
            Array.Copy(pe.Bytes, 0, finalPe, 0, baseLen);
            Array.Copy(newRsrc, 0, finalPe, (int)newRawPtr, newRsrc.Length);

            // Write new section header ".rsrc2\0\0"
            byte[] secName = Encoding.ASCII.GetBytes(".rsrc2\0\0");
            Array.Copy(secName, 0, finalPe, newSecHdrOff, 8);
            Array.Copy(BitConverter.GetBytes(newVSize), 0, finalPe, newSecHdrOff + 8, 4);
            Array.Copy(BitConverter.GetBytes(newVA), 0, finalPe, newSecHdrOff + 12, 4);
            Array.Copy(BitConverter.GetBytes(newRawSize), 0, finalPe, newSecHdrOff + 16, 4);
            Array.Copy(BitConverter.GetBytes(newRawPtr), 0, finalPe, newSecHdrOff + 20, 4);
            // Characteristics: IMAGE_SCN_CNT_INITIALIZED_DATA (0x40) | IMAGE_SCN_MEM_READ (0x40000000)
            Array.Copy(BitConverter.GetBytes(0x40000040u), 0, finalPe, newSecHdrOff + 36, 4);

            // Increment NumberOfSections
            ushort newNumSec = (ushort)(pe.NumberOfSections + 1);
            Array.Copy(BitConverter.GetBytes(newNumSec), 0, finalPe, pe.PeOffset + 6, 2);

            // Point DataDirectory[2] (Resource Table) to new section
            Array.Copy(BitConverter.GetBytes(newVA), 0, finalPe, pe.DataDirOffset + 2 * 8, 4);
            Array.Copy(BitConverter.GetBytes(newVSize), 0, finalPe, pe.DataDirOffset + 2 * 8 + 4, 4);

            // Clear Certificate DataDirectory[4]
            Array.Clear(finalPe, pe.DataDirOffset + 4 * 8, 8);

            // Update SizeOfImage
            uint newSizeOfImage = AlignUp(newVA + newVSize, pe.SectionAlignment);
            Array.Copy(BitConverter.GetBytes(newSizeOfImage), 0, finalPe, pe.OptHeaderOffset + 56, 4);
        }

        // Write file & fix PE OptionalHeader.CheckSum via imagehlp.dll
        var attrs = File.GetAttributes(path);
        if ((attrs & FileAttributes.ReadOnly) != 0)
            File.SetAttributes(path, attrs & ~FileAttributes.ReadOnly);
        File.WriteAllBytes(path, finalPe);

        uint hdrSum, checkSum;
        if (MapFileAndCheckSumW(path, out hdrSum, out checkSum) == 0)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            using (var bw = new BinaryWriter(fs))
            {
                fs.Position = pe.OptHeaderOffset + 64;
                bw.Write(checkSum);
            }
        }
    }

    // =========================================================================
    // 2. String & Dialog Patching ("Windows" -> "MASK 11", protecting paths)
    // =========================================================================
    public static string ReplaceBrand(string input, string brand)
    {
        if (string.IsNullOrEmpty(input)) return input;
        if (input.IndexOf("Windows", StringComparison.OrdinalIgnoreCase) < 0) return input;

        var protectedTokens = new List<string>();
        string work = Regex.Replace(input,
            @"(?:mshelp://[^\s""<>]+|[A-Za-z]:\\[^\s""<>]*Windows[^\s""<>]*|\\Windows(?:\\[^\s""<>]*)?|Windows\.old|Windows\\[^\s""<>]*|/windows[^\s""<>]*|répertoire_Windows)",
            m => {
                int idx = protectedTokens.Count;
                protectedTokens.Add(m.Value);
                return "\uE000P" + idx + "\uE001";
            },
            RegexOptions.IgnoreCase);

        work = Regex.Replace(work, @"Microsoft[\s\u00A0]+Windows[\s\u00A0]+(?:11|10)", brand, RegexOptions.IgnoreCase);
        work = Regex.Replace(work, @"Microsoft[\s\u00A0]+Windows\b", brand, RegexOptions.IgnoreCase);
        work = Regex.Replace(work, @"Windows[\s\u00A0]+(?:11|10)\b", brand, RegexOptions.IgnoreCase);
        work = Regex.Replace(work, @"&Windows\b", "&" + brand, RegexOptions.IgnoreCase);
        work = Regex.Replace(work, @"\bWindows\b", brand, RegexOptions.IgnoreCase);

        for (int i = 0; i < protectedTokens.Count; i++)
            work = work.Replace("\uE000P" + i + "\uE001", protectedTokens[i]);
        return work;
    }

    private static string ReadUtf16Z(byte[] buf, ref int pos)
    {
        int start = pos;
        while (pos + 1 < buf.Length)
        {
            ushort ch = BitConverter.ToUInt16(buf, pos);
            pos += 2;
            if (ch == 0) return Encoding.Unicode.GetString(buf, start, pos - start - 2);
        }
        throw new InvalidDataException("Unterminated UTF-16 string in dialog");
    }

    private static void WriteUtf16Z(BinaryWriter bw, string s)
    {
        if (!string.IsNullOrEmpty(s)) bw.Write(Encoding.Unicode.GetBytes(s));
        bw.Write((ushort)0);
    }

    private static void CopyOrPatchSzOrOrd(byte[] buf, ref int pos, BinaryWriter bw, bool patchText, string brand, ref int changes)
    {
        if (pos + 2 > buf.Length) throw new InvalidDataException("EOF in sz_Or_Ord");
        ushort first = BitConverter.ToUInt16(buf, pos);
        if (first == 0x0000) { bw.Write((ushort)0x0000); pos += 2; }
        else if (first == 0xFFFF)
        {
            if (pos + 4 > buf.Length) throw new InvalidDataException("EOF in ordinal");
            bw.Write((ushort)0xFFFF);
            bw.Write(BitConverter.ToUInt16(buf, pos + 2));
            pos += 4;
        }
        else
        {
            string s = ReadUtf16Z(buf, ref pos);
            if (patchText)
            {
                string r = ReplaceBrand(s, brand);
                if (r != s) { s = r; changes++; }
            }
            WriteUtf16Z(bw, s);
        }
    }

    private static void Align4Read(ref int pos) { pos = (pos + 3) & ~3; }
    private static void Align4Write(MemoryStream ms) { while ((ms.Position & 3) != 0) ms.WriteByte(0); }

    private static byte[] TryPatchDialog(byte[] buf, string brand, out int changes)
    {
        changes = 0;
        if (buf.Length < 18) return null;
        try
        {
            int pos = 0;
            ushort w1 = BitConverter.ToUInt16(buf, 0);
            ushort w2 = BitConverter.ToUInt16(buf, 2);
            bool isEx = (w1 == 1 && w2 == 0xFFFF);

            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms))
            {
                uint style;
                ushort itemCount;
                if (isEx)
                {
                    if (buf.Length < 26) return null;
                    style = BitConverter.ToUInt32(buf, 12);
                    itemCount = BitConverter.ToUInt16(buf, 16);
                    bw.Write(buf, 0, 26);
                    pos = 26;
                }
                else
                {
                    style = BitConverter.ToUInt32(buf, 0);
                    itemCount = BitConverter.ToUInt16(buf, 8);
                    bw.Write(buf, 0, 18);
                    pos = 18;
                }

                CopyOrPatchSzOrOrd(buf, ref pos, bw, false, brand, ref changes);
                CopyOrPatchSzOrOrd(buf, ref pos, bw, false, brand, ref changes);

                string title = ReadUtf16Z(buf, ref pos);
                string newTitle = ReplaceBrand(title, brand);
                if (newTitle != title) { title = newTitle; changes++; }
                WriteUtf16Z(bw, title);

                if ((style & 0x40) != 0)
                {
                    if (isEx) { if (pos + 6 > buf.Length) return null; bw.Write(buf, pos, 6); pos += 6; }
                    else { if (pos + 2 > buf.Length) return null; bw.Write(buf, pos, 2); pos += 2; }
                    string fontName = ReadUtf16Z(buf, ref pos);
                    WriteUtf16Z(bw, fontName);
                }

                for (int i = 0; i < itemCount; i++)
                {
                    Align4Read(ref pos);
                    Align4Write(ms);
                    if (isEx) { if (pos + 24 > buf.Length) return null; bw.Write(buf, pos, 24); pos += 24; }
                    else { if (pos + 18 > buf.Length) return null; bw.Write(buf, pos, 18); pos += 18; }

                    CopyOrPatchSzOrOrd(buf, ref pos, bw, false, brand, ref changes);
                    CopyOrPatchSzOrOrd(buf, ref pos, bw, true, brand, ref changes);

                    if (pos + 2 > buf.Length) return null;
                    ushort extraCount = BitConverter.ToUInt16(buf, pos);
                    bw.Write(extraCount);
                    pos += 2;
                    if (extraCount > 0)
                    {
                        if (pos + extraCount > buf.Length) return null;
                        bw.Write(buf, pos, extraCount);
                        pos += extraCount;
                    }
                }

                if (pos > buf.Length || (buf.Length - pos) > 3) return null;
                while (pos < buf.Length) bw.Write(buf[pos++]);
                return changes > 0 ? ms.ToArray() : null;
            }
        }
        catch { return null; }
    }

    private static byte[] TryPatchStringBlock(byte[] buf, string brand, out int changes)
    {
        changes = 0;
        int pos = 0;
        var strings = new string[16];
        for (int i = 0; i < 16; i++)
        {
            if (pos + 2 > buf.Length) { strings[i] = ""; continue; }
            ushort len = BitConverter.ToUInt16(buf, pos);
            pos += 2;
            if (len > 0)
            {
                if (pos + len * 2 > buf.Length) return null;
                string s = Encoding.Unicode.GetString(buf, pos, len * 2);
                pos += len * 2;
                string r = ReplaceBrand(s, brand);
                if (r != s) { s = r; changes++; }
                strings[i] = s;
            }
            else strings[i] = "";
        }
        if (changes == 0) return null;

        using (var ms = new MemoryStream())
        using (var bw = new BinaryWriter(ms))
        {
            for (int i = 0; i < 16; i++)
            {
                bw.Write((ushort)strings[i].Length);
                if (strings[i].Length > 0) bw.Write(Encoding.Unicode.GetBytes(strings[i]));
            }
            return ms.ToArray();
        }
    }

    public static string PatchTextResources(string pePath, string brand)
    {
        PeFile pe = LoadPe(pePath);
        int strChanges = 0, dlgChanges = 0, blocks = 0, dlgSkipped = 0;

        foreach (var t in pe.ResourceTree)
        {
            if (t.TypeKey.IsNamed) continue;
            if (t.TypeKey.Id == 6) // RT_STRING
            {
                foreach (var n in t.Names)
                {
                    foreach (var l in n.Langs)
                    {
                        int c;
                        byte[] patched = TryPatchStringBlock(l.Data, brand, out c);
                        if (patched != null) { l.Data = patched; strChanges += c; blocks++; }
                    }
                }
            }
            else if (t.TypeKey.Id == 5) // RT_DIALOG
            {
                foreach (var n in t.Names)
                {
                    foreach (var l in n.Langs)
                    {
                        string rawU = Encoding.Unicode.GetString(l.Data);
                        bool hadWin = rawU.IndexOf("Windows", StringComparison.OrdinalIgnoreCase) >= 0;
                        int c;
                        byte[] patched = TryPatchDialog(l.Data, brand, out c);
                        if (patched != null) { l.Data = patched; dlgChanges += c; blocks++; }
                        else if (hadWin && ReplaceBrand(rawU, brand) != rawU) dlgSkipped++;
                    }
                }
            }
        }

        if (blocks == 0) return "NO_CHANGES";
        SavePeWithRebuiltRsrc(pe, pePath);
        return string.Format("OK (strings={0}, dialogs={1}, blocks={2}, skippedDlgs={3})", strChanges, dlgChanges, blocks, dlgSkipped);
    }

    public static string PatchImageResource(string pePath, string resType, uint resId, string imageFilePath)
    {
        byte[] imgBytes = File.ReadAllBytes(imageFilePath);
        bool byName = true;
        uint typeId = 0;
        if (resType.Equals("BITMAP", StringComparison.OrdinalIgnoreCase)) { byName = false; typeId = 2; }
        else if (uint.TryParse(resType, out typeId)) { byName = false; }

        if (!byName && typeId == 2 && imgBytes.Length > 14 && imgBytes[0] == 0x42 && imgBytes[1] == 0x4D)
        {
            byte[] dib = new byte[imgBytes.Length - 14];
            Array.Copy(imgBytes, 14, dib, 0, dib.Length);
            imgBytes = dib;
        }

        PeFile pe = LoadPe(pePath);
        int replaced = 0;
        foreach (var t in pe.ResourceTree)
        {
            if (!t.TypeKey.Matches(resType, typeId, byName)) continue;
            foreach (var n in t.Names)
            {
                if (!n.NameKey.IsNamed && n.NameKey.Id == resId)
                {
                    foreach (var l in n.Langs)
                    {
                        l.Data = imgBytes;
                        replaced++;
                    }
                }
            }
        }

        if (replaced == 0) return "RES_NOT_FOUND";
        SavePeWithRebuiltRsrc(pe, pePath);
        return string.Format("OK (langs={0}, bytes={1})", replaced, imgBytes.Length);
    }

    public static string PatchIconGroup(string pePath, uint groupId, string icoFilePath)
    {
        byte[] ico = File.ReadAllBytes(icoFilePath);
        if (ico.Length < 22 || BitConverter.ToUInt16(ico, 2) != 1)
            throw new InvalidDataException("Invalid ICO file: " + icoFilePath);
        ushort count = BitConverter.ToUInt16(ico, 4);
        if (count == 0 || ico.Length < 6 + count * 16)
            throw new InvalidDataException("Truncated ICO file: " + icoFilePath);

        PeFile pe = LoadPe(pePath);

        // Locate RT_GROUP_ICON (14) and target group node
        ResTypeNode grpType = null;
        ResTypeNode icoType = null;
        foreach (var t in pe.ResourceTree)
        {
            if (!t.TypeKey.IsNamed && t.TypeKey.Id == 14) grpType = t;
            if (!t.TypeKey.IsNamed && t.TypeKey.Id == 3)  icoType = t;
        }
        if (grpType == null) return "NO_GROUP_ICON";

        ResNameNode targetGrp = null;
        foreach (var n in grpType.Names)
        {
            if (!n.NameKey.IsNamed && n.NameKey.Id == groupId) { targetGrp = n; break; }
        }
        if (targetGrp == null || targetGrp.Langs.Count == 0) return "GROUP_NOT_FOUND";

        if (icoType == null)
        {
            icoType = new ResTypeNode { TypeKey = new ResKey { Id = 3 } };
            pe.ResourceTree.Add(icoType);
        }

        // Find highest existing RT_ICON ID so we allocate fresh non-conflicting IDs
        uint nextIconId = 1;
        foreach (var n in icoType.Names)
        {
            if (!n.NameKey.IsNamed && n.NameKey.Id >= nextIconId) nextIconId = n.NameKey.Id + 1;
        }

        // Collect icon IDs referenced by OTHER groups so we never delete shared icons
        var otherGroupIconIds = new HashSet<uint>();
        foreach (var n in grpType.Names)
        {
            if (n == targetGrp) continue;
            foreach (var l in n.Langs)
            {
                if (l.Data.Length >= 6)
                {
                    ushort oc = BitConverter.ToUInt16(l.Data, 4);
                    for (int i = 0; i < oc && 6 + (i + 1) * 14 <= l.Data.Length; i++)
                        otherGroupIconIds.Add(BitConverter.ToUInt16(l.Data, 6 + i * 14 + 12));
                }
            }
        }

        // Remove old RT_ICON entries belonging exclusively to targetGrp
        var toRemove = new HashSet<uint>();
        foreach (var l in targetGrp.Langs)
        {
            if (l.Data.Length >= 6)
            {
                ushort oc = BitConverter.ToUInt16(l.Data, 4);
                for (int i = 0; i < oc && 6 + (i + 1) * 14 <= l.Data.Length; i++)
                {
                    uint oldId = BitConverter.ToUInt16(l.Data, 6 + i * 14 + 12);
                    if (!otherGroupIconIds.Contains(oldId)) toRemove.Add(oldId);
                }
            }
        }
        icoType.Names.RemoveAll(n => !n.NameKey.IsNamed && toRemove.Contains(n.NameKey.Id));

        // Insert new RT_ICON frames and build GRPICONDIR for each language of targetGrp
        foreach (var grpLeaf in targetGrp.Langs)
        {
            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms))
            {
                bw.Write((ushort)0);
                bw.Write((ushort)1);
                bw.Write(count);

                for (int i = 0; i < count; i++)
                {
                    int off = 6 + i * 16;
                    byte w = ico[off];
                    byte h = ico[off + 1];
                    byte colors = ico[off + 2];
                    byte resv = ico[off + 3];
                    ushort planes = BitConverter.ToUInt16(ico, off + 4);
                    ushort bpp = BitConverter.ToUInt16(ico, off + 6);
                    uint bytesInRes = BitConverter.ToUInt32(ico, off + 8);
                    uint imgOffset = BitConverter.ToUInt32(ico, off + 12);

                    byte[] frameData = new byte[bytesInRes];
                    Array.Copy(ico, imgOffset, frameData, 0, bytesInRes);

                    uint assignedId = nextIconId++;
                    var iconNode = new ResNameNode { NameKey = new ResKey { Id = assignedId } };
                    iconNode.Langs.Add(new ResLeaf
                    {
                        LangKey = new ResKey { Id = grpLeaf.LangKey.Id, Name = grpLeaf.LangKey.Name },
                        Data = frameData,
                        CodePage = grpLeaf.CodePage,
                        Reserved = 0
                    });
                    icoType.Names.Add(iconNode);

                    // GRPICONDIRENTRY (14 bytes)
                    bw.Write(w);
                    bw.Write(h);
                    bw.Write(colors);
                    bw.Write(resv);
                    bw.Write(planes);
                    bw.Write(bpp);
                    bw.Write(bytesInRes);
                    bw.Write((ushort)assignedId);
                }
                grpLeaf.Data = ms.ToArray();
            }
        }

        SavePeWithRebuiltRsrc(pe, pePath);
        return string.Format("OK (frames={0}, langs={1})", count, targetGrp.Langs.Count);
    }
}
"@

if (-not ([System.Management.Automation.PSTypeName]'Mask11PeResourceEditor').Type) {
    Add-Type -TypeDefinition $csCode -Language CSharp
}

Write-Output "=== MASK 11 PE Resource Patcher (MUI/LN Native .rsrc Rebuilder) ==="
Write-Output "TargetRoot : $TargetRoot"
Write-Output "BrandName  : $BrandName"

# 1. Patch text resources in all installer MUI files & MediaSetupUIMgr.dll
$textTargets = @(
    'sources\fr-FR\w32uires.dll.mui',
    'sources\fr-FR\spwizres.dll.mui',
    'sources\fr-FR\arunres.dll.mui',
    'sources\fr-FR\MediaSetupUIMgr.dll.mui',
    'sources\fr-FR\SetupPrep.exe.mui',
    'sources\fr-FR\setup.exe.mui',
    'sources\fr-FR\rollback.exe.mui',
    'sources\fr-FR\SetupCore.dll.mui',
    'sources\fr-FR\setupplatform.exe.mui',
    'sources\fr-FR\setupcompat.dll.mui',
    'sources\fr-FR\upgloader.dll.mui',
    'sources\MediaSetupUIMgr.dll',
    'sources\asz\fr-FR\w32uires.dll.mui',
    'sources\asz\fr-FR\spwizres.dll.mui',
    'sources\asz\fr-FR\arunres.dll.mui',
    'sources\recovery\fr-FR\RecEnv.exe.mui',
    'sources\recovery\fr-FR\StartRep.exe.mui',
    'Windows\Branding\Basebrd\fr-FR\basebrd.dll.mui',
    'Windows\System32\fr-FR\winver.exe.mui'
)

Write-Output "`n--- Patching MUI & UI text resources -> '$BrandName' ---"
foreach ($rel in $textTargets) {
    $full = Join-Path $TargetRoot $rel
    if (Test-Path $full) {
        $res = [Mask11PeResourceEditor]::PatchTextResources($full, $BrandName)
        Write-Output "  [TEXT] $rel -> $res"
    }
}

# 2. Patch DLL/EXE image & icon resources from 02_Custom_Assets\DLL_Overrides\
$dllMap = @{
    'spwizimg'        = @('sources\spwizimg.dll', 'sources\asz\spwizimg.dll')
    'w32uiimg'        = @('sources\w32uiimg.dll')
    'ARUNIMG'         = @('sources\ARUNIMG.dll', 'sources\arunimg.dll', 'sources\asz\arunimg.dll')
    'MediaSetupUIMgr' = @('sources\MediaSetupUIMgr.dll')
    'SetupPrep'       = @('sources\SetupPrep.exe', 'sources\setupprep.exe')
    'setup_exe'       = @('setup.exe', 'sources\setup.exe')
    'shellbrd'        = @('Windows\Branding\ShellBrd\shellbrd.dll', 'Windows\Branding\shellbrd\shellbrd.dll')
    'basebrd'         = @('Windows\Branding\Basebrd\basebrd.dll')
}

$overrideDir = Join-Path $CustomAssetsRoot 'DLL_Overrides'
if (Test-Path $overrideDir) {
    Write-Output "`n--- Patching DLL/EXE image & icon overrides from $overrideDir ---"
    Get-ChildItem $overrideDir -File | Sort-Object Name | ForEach-Object {
        if ($_.BaseName -match '^([A-Za-z0-9_]+)_([A-Za-z0-9]+)_(\d+)$') {
            $prefix  = $Matches[1]
            $resType = $Matches[2]
            $resId   = [uint32]$Matches[3]
            if ($dllMap.ContainsKey($prefix)) {
                $seenPaths = @{}
                foreach ($relDll in $dllMap[$prefix]) {
                    $fullDll = Join-Path $TargetRoot $relDll
                    $norm = $fullDll.ToLowerInvariant()
                    if ((Test-Path $fullDll) -and (-not $seenPaths.ContainsKey($norm))) {
                        $seenPaths[$norm] = $true
                        if ($resType -eq 'ICON') {
                            $res = [Mask11PeResourceEditor]::PatchIconGroup($fullDll, $resId, $_.FullName)
                            Write-Output "  [ICO ] $relDll [ICON/$resId] <- $($_.Name) : $res"
                        } else {
                            $res = [Mask11PeResourceEditor]::PatchImageResource($fullDll, $resType, $resId, $_.FullName)
                            Write-Output "  [IMG ] $relDll [$resType/$resId] <- $($_.Name) : $res"
                        }
                    }
                }
            }
        }
    }
}
Write-Output "=== Patch-Mask11Resources complete ==="
