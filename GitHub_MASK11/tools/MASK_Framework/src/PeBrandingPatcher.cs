using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace MaskFramework
{
    // Native PE32/PE32+ .rsrc Tree Rebuilder & Branding Patcher
    // Safely re-patches Microsoft's updated basebrd.dll, basebrd.dll.mui, shellbrd.dll & winver.exe.mui IN-PLACE
    // after any Windows Cumulative Update — works on every language via universal SIDs (*S-1-5-18 & *S-1-5-32-544)!
    public static class PeBrandingPatcher
    {
        [DllImport("imagehlp.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern uint MapFileAndCheckSumW(string Filename, out uint HeaderSum, out uint CheckSum);

        private class ResKey : IComparable<ResKey>
        {
            public string Name;
            public uint Id;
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

        private class ResLeaf { public ResKey LangKey; public byte[] Data; public uint CodePage; public uint Reserved; }
        private class ResNameNode { public ResKey NameKey; public List<ResLeaf> Langs = new List<ResLeaf>(); }
        private class ResTypeNode { public ResKey TypeKey; public List<ResNameNode> Names = new List<ResNameNode>(); }

        private class PeSection
        {
            public int HeaderOffset;
            public string Name;
            public uint VirtualSize, VirtualAddress, SizeOfRawData, PointerToRawData, Characteristics;
        }

        private class PeFile
        {
            public byte[] Bytes;
            public int PeOffset, OptHeaderOffset, DataDirOffset;
            public ushort NumberOfSections, OptHeaderSize;
            public bool IsPe64;
            public uint SectionAlignment, FileAlignment, RsrcRva, RsrcSize, CertOffset, CertSize;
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
                    return (int)(s.PointerToRawData + (rva - s.VirtualAddress));
            }
            return -1;
        }

        private static ResKey ReadResKey(byte[] buf, int rsrcBaseOff, uint nameOrId)
        {
            if ((nameOrId & 0x80000000u) != 0)
            {
                int strOff = rsrcBaseOff + (int)(nameOrId & 0x7FFFFFFFu);
                ushort charLen = BitConverter.ToUInt16(buf, strOff);
                return new ResKey { Name = Encoding.Unicode.GetString(buf, strOff + 2, charLen * 2) };
            }
            return new ResKey { Id = nameOrId & 0xFFFFu };
        }

        private static PeFile LoadPe(string path)
        {
            var pe = new PeFile { Bytes = File.ReadAllBytes(path) };
            byte[] b = pe.Bytes;
            if (b.Length < 0x100 || b[0] != 0x4D || b[1] != 0x5A) throw new InvalidDataException("Not a PE file");
            pe.PeOffset = BitConverter.ToInt32(b, 0x3C);
            if (BitConverter.ToUInt32(b, pe.PeOffset) != 0x00004550u) throw new InvalidDataException("Invalid PE");

            pe.NumberOfSections = BitConverter.ToUInt16(b, pe.PeOffset + 6);
            pe.OptHeaderSize = BitConverter.ToUInt16(b, pe.PeOffset + 20);
            pe.OptHeaderOffset = pe.PeOffset + 24;
            ushort magic = BitConverter.ToUInt16(b, pe.OptHeaderOffset);
            pe.IsPe64 = (magic == 0x20B);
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
                    pe.RsrcSecIndex = i;
            }
            if (pe.RsrcRva == 0 || pe.RsrcSecIndex < 0) return pe;

            int rsrcBase = RvaToFileOffset(pe, pe.RsrcRva);
            int tCount = BitConverter.ToUInt16(b, rsrcBase + 12) + BitConverter.ToUInt16(b, rsrcBase + 14);
            for (int ti = 0; ti < tCount; ti++)
            {
                int teOff = rsrcBase + 16 + ti * 8;
                uint tSub = BitConverter.ToUInt32(b, teOff + 4);
                if ((tSub & 0x80000000u) == 0) continue;
                var typeNode = new ResTypeNode { TypeKey = ReadResKey(b, rsrcBase, BitConverter.ToUInt32(b, teOff)) };
                int nameDirOff = rsrcBase + (int)(tSub & 0x7FFFFFFFu);
                int nCount = BitConverter.ToUInt16(b, nameDirOff + 12) + BitConverter.ToUInt16(b, nameDirOff + 14);
                for (int ni = 0; ni < nCount; ni++)
                {
                    int neOff = nameDirOff + 16 + ni * 8;
                    uint nSub = BitConverter.ToUInt32(b, neOff + 4);
                    if ((nSub & 0x80000000u) == 0) continue;
                    var nameNode = new ResNameNode { NameKey = ReadResKey(b, rsrcBase, BitConverter.ToUInt32(b, neOff)) };
                    int langDirOff = rsrcBase + (int)(nSub & 0x7FFFFFFFu);
                    int lCount = BitConverter.ToUInt16(b, langDirOff + 12) + BitConverter.ToUInt16(b, langDirOff + 14);
                    for (int li = 0; li < lCount; li++)
                    {
                        int leOff = langDirOff + 16 + li * 8;
                        uint lDataOff = BitConverter.ToUInt32(b, leOff + 4);
                        if ((lDataOff & 0x80000000u) != 0) continue;
                        int deOff = rsrcBase + (int)lDataOff;
                        uint dataRva = BitConverter.ToUInt32(b, deOff);
                        uint dataSize = BitConverter.ToUInt32(b, deOff + 4);
                        int dataFileOff = RvaToFileOffset(pe, dataRva);
                        if (dataFileOff < 0 || dataFileOff + (int)dataSize > b.Length) continue;
                        byte[] data = new byte[dataSize];
                        Array.Copy(b, dataFileOff, data, 0, (int)dataSize);
                        nameNode.Langs.Add(new ResLeaf
                        {
                            LangKey = ReadResKey(b, rsrcBase, BitConverter.ToUInt32(b, leOff)),
                            Data = data,
                            CodePage = BitConverter.ToUInt32(b, deOff + 8),
                            Reserved = BitConverter.ToUInt32(b, deOff + 12)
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
            tree.Sort((a, b) => a.TypeKey.CompareTo(b.TypeKey));
            foreach (var t in tree)
            {
                t.Names.Sort((a, b) => a.NameKey.CompareTo(b.NameKey));
                foreach (var n in t.Names) n.Langs.Sort((a, b) => a.LangKey.CompareTo(b.LangKey));
            }
            uint cur = (uint)(16 + tree.Count * 8);
            var nameDirOffs = new Dictionary<ResTypeNode, uint>();
            foreach (var t in tree) { nameDirOffs[t] = cur; cur += (uint)(16 + t.Names.Count * 8); }
            var langDirOffs = new Dictionary<ResNameNode, uint>();
            foreach (var t in tree) foreach (var n in t.Names) { langDirOffs[n] = cur; cur += (uint)(16 + n.Langs.Count * 8); }
            var dataEntOffs = new Dictionary<ResLeaf, uint>();
            foreach (var t in tree) foreach (var n in t.Names) foreach (var l in n.Langs) { dataEntOffs[l] = cur; cur += 16; }

            var strOffs = new Dictionary<string, uint>(StringComparer.Ordinal);
            var strOrder = new List<string>();
            Action<ResKey> regStr = k => { if (k.IsNamed && !strOffs.ContainsKey(k.Name)) { strOffs[k.Name] = cur; strOrder.Add(k.Name); cur += (uint)(2 + k.Name.Length * 2); } };
            foreach (var t in tree) { regStr(t.TypeKey); foreach (var n in t.Names) { regStr(n.NameKey); foreach (var l in n.Langs) regStr(l.LangKey); } }
            cur = AlignUp(cur, 4);

            var dataBlobOffs = new Dictionary<ResLeaf, uint>();
            foreach (var t in tree) foreach (var n in t.Names) foreach (var l in n.Langs) { cur = AlignUp(cur, 4); dataBlobOffs[l] = cur; cur += (uint)l.Data.Length; }

            byte[] outBuf = new byte[cur];
            using (var ms = new MemoryStream(outBuf))
            using (var bw = new BinaryWriter(ms))
            {
                Func<ResKey, uint> encKey = k => k.IsNamed ? (0x80000000u | strOffs[k.Name]) : k.Id;
                ms.Position = 0;
                ushort rn = 0, ri = 0; foreach (var t in tree) { if (t.TypeKey.IsNamed) rn++; else ri++; }
                bw.Write((uint)0); bw.Write((uint)0); bw.Write((ushort)0); bw.Write((ushort)0); bw.Write(rn); bw.Write(ri);
                foreach (var t in tree) { bw.Write(encKey(t.TypeKey)); bw.Write(0x80000000u | nameDirOffs[t]); }

                foreach (var t in tree)
                {
                    ms.Position = nameDirOffs[t];
                    ushort nn = 0, ni = 0; foreach (var n in t.Names) { if (n.NameKey.IsNamed) nn++; else ni++; }
                    bw.Write((uint)0); bw.Write((uint)0); bw.Write((ushort)0); bw.Write((ushort)0); bw.Write(nn); bw.Write(ni);
                    foreach (var n in t.Names) { bw.Write(encKey(n.NameKey)); bw.Write(0x80000000u | langDirOffs[n]); }
                }
                foreach (var t in tree) foreach (var n in t.Names)
                {
                    ms.Position = langDirOffs[n];
                    ushort ln = 0, li = 0; foreach (var l in n.Langs) { if (l.LangKey.IsNamed) ln++; else li++; }
                    bw.Write((uint)0); bw.Write((uint)0); bw.Write((ushort)0); bw.Write((ushort)0); bw.Write(ln); bw.Write(li);
                    foreach (var l in n.Langs) { bw.Write(encKey(l.LangKey)); bw.Write(dataEntOffs[l]); }
                }
                foreach (var t in tree) foreach (var n in t.Names) foreach (var l in n.Langs)
                {
                    ms.Position = dataEntOffs[l];
                    bw.Write(sectionBaseRva + dataBlobOffs[l]); bw.Write((uint)l.Data.Length); bw.Write(l.CodePage); bw.Write(l.Reserved);
                }
                foreach (var s in strOrder) { ms.Position = strOffs[s]; bw.Write((ushort)s.Length); bw.Write(Encoding.Unicode.GetBytes(s)); }
                foreach (var t in tree) foreach (var n in t.Names) foreach (var l in n.Langs) { ms.Position = dataBlobOffs[l]; bw.Write(l.Data); }
            }
            return outBuf;
        }

        private static void SavePe(PeFile pe, string outPath)
        {
            int baseLen = pe.Bytes.Length;
            if (pe.CertOffset != 0 && pe.CertSize != 0 && pe.CertOffset + pe.CertSize == (uint)baseLen)
                baseLen = (int)pe.CertOffset;

            bool rsrcIsLast = (pe.RsrcSecIndex == pe.Sections.Count - 1);
            byte[] finalPe;
            if (rsrcIsLast)
            {
                PeSection rs = pe.Sections[pe.RsrcSecIndex];
                byte[] newRsrc = SerializeRsrcSection(pe.ResourceTree, rs.VirtualAddress);
                uint newVSize = (uint)newRsrc.Length;
                uint newRawSize = AlignUp(newVSize, pe.FileAlignment);
                finalPe = new byte[rs.PointerToRawData + newRawSize];
                Array.Copy(pe.Bytes, 0, finalPe, 0, (int)rs.PointerToRawData);
                Array.Copy(newRsrc, 0, finalPe, (int)rs.PointerToRawData, newRsrc.Length);
                Array.Copy(BitConverter.GetBytes(newVSize), 0, finalPe, rs.HeaderOffset + 8, 4);
                Array.Copy(BitConverter.GetBytes(newRawSize), 0, finalPe, rs.HeaderOffset + 16, 4);
                Array.Copy(BitConverter.GetBytes(rs.VirtualAddress), 0, finalPe, pe.DataDirOffset + 16, 4);
                Array.Copy(BitConverter.GetBytes(newVSize), 0, finalPe, pe.DataDirOffset + 20, 4);
                Array.Clear(finalPe, pe.DataDirOffset + 32, 8);
                Array.Copy(BitConverter.GetBytes(AlignUp(rs.VirtualAddress + newVSize, pe.SectionAlignment)), 0, finalPe, pe.OptHeaderOffset + 56, 4);
            }
            else
            {
                int newSecHdrOff = pe.OptHeaderOffset + pe.OptHeaderSize + pe.NumberOfSections * 40;
                PeSection lastSec = pe.Sections[pe.Sections.Count - 1];
                uint newVA = AlignUp(lastSec.VirtualAddress + Math.Max(lastSec.VirtualSize, lastSec.SizeOfRawData), pe.SectionAlignment);
                uint newRawPtr = AlignUp((uint)baseLen, pe.FileAlignment);
                byte[] newRsrc = SerializeRsrcSection(pe.ResourceTree, newVA);
                uint newVSize = (uint)newRsrc.Length;
                uint newRawSize = AlignUp(newVSize, pe.FileAlignment);
                finalPe = new byte[newRawPtr + newRawSize];
                Array.Copy(pe.Bytes, 0, finalPe, 0, baseLen);
                Array.Copy(newRsrc, 0, finalPe, (int)newRawPtr, newRsrc.Length);
                Array.Copy(Encoding.ASCII.GetBytes(".rsrc2\0\0"), 0, finalPe, newSecHdrOff, 8);
                Array.Copy(BitConverter.GetBytes(newVSize), 0, finalPe, newSecHdrOff + 8, 4);
                Array.Copy(BitConverter.GetBytes(newVA), 0, finalPe, newSecHdrOff + 12, 4);
                Array.Copy(BitConverter.GetBytes(newRawSize), 0, finalPe, newSecHdrOff + 16, 4);
                Array.Copy(BitConverter.GetBytes(newRawPtr), 0, finalPe, newSecHdrOff + 20, 4);
                Array.Copy(BitConverter.GetBytes(0x40000040u), 0, finalPe, newSecHdrOff + 36, 4);
                Array.Copy(BitConverter.GetBytes((ushort)(pe.NumberOfSections + 1)), 0, finalPe, pe.PeOffset + 6, 2);
                Array.Copy(BitConverter.GetBytes(newVA), 0, finalPe, pe.DataDirOffset + 16, 4);
                Array.Copy(BitConverter.GetBytes(newVSize), 0, finalPe, pe.DataDirOffset + 20, 4);
                Array.Clear(finalPe, pe.DataDirOffset + 32, 8);
                Array.Copy(BitConverter.GetBytes(AlignUp(newVA + newVSize, pe.SectionAlignment)), 0, finalPe, pe.OptHeaderOffset + 56, 4);
            }

            File.WriteAllBytes(outPath, finalPe);
            uint hdrSum, checkSum;
            if (MapFileAndCheckSumW(outPath, out hdrSum, out checkSum) == 0)
            {
                using (var fs = new FileStream(outPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                using (var bw = new BinaryWriter(fs))
                {
                    fs.Position = pe.OptHeaderOffset + 64;
                    bw.Write(checkSum);
                }
            }
        }

        private static string ReplaceBrandText(string input, string brand)
        {
            if (string.IsNullOrEmpty(input) || input.IndexOf("Windows", StringComparison.OrdinalIgnoreCase) < 0) return input;
            string work = Regex.Replace(input, @"Microsoft[\s\u00A0]+Windows[\s\u00A0]+(?:11|10)", brand, RegexOptions.IgnoreCase);
            work = Regex.Replace(work, @"Microsoft[\s\u00A0]+Windows\b", brand, RegexOptions.IgnoreCase);
            work = Regex.Replace(work, @"Windows[\s\u00A0]+(?:11|10)\b", brand, RegexOptions.IgnoreCase);
            work = Regex.Replace(work, @"\bWindows\b", brand, RegexOptions.IgnoreCase);
            return work;
        }

        private static byte[] LoadEmbeddedBytes(string resName)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resName))
            {
                if (s == null) return null;
                using (var ms = new MemoryStream()) { s.CopyTo(ms); return ms.ToArray(); }
            }
        }

        public static bool PatchBrandingImages(string dllPath, Dictionary<uint, string> resIdToEmbeddedName, out int patchedCount)
        {
            patchedCount = 0;
            if (!File.Exists(dllPath)) return false;
            PeFile pe = LoadPe(dllPath);
            foreach (var t in pe.ResourceTree)
            {
                if (!t.TypeKey.Matches("IMAGE", 0, true)) continue;
                foreach (var n in t.Names)
                {
                    if (n.NameKey.IsNamed) continue;
                    string embName;
                    if (resIdToEmbeddedName.TryGetValue(n.NameKey.Id, out embName))
                    {
                        byte[] img = LoadEmbeddedBytes(embName);
                        if (img == null) continue;
                        foreach (var l in n.Langs)
                        {
                            // Skip if already identical bytes (already MASK 11!)
                            if (l.Data.Length == img.Length)
                            {
                                bool same = true;
                                for (int i = 0; i < img.Length; i++) if (l.Data[i] != img[i]) { same = false; break; }
                                if (same) continue;
                            }
                            l.Data = img;
                            patchedCount++;
                        }
                    }
                }
            }
            if (patchedCount == 0) return false;
            string tmpOut = dllPath + ".mask_new";
            SavePe(pe, tmpOut);
            ReplaceSystemFileSafely(dllPath, tmpOut);
            return true;
        }

        public static bool PatchMuiStrings(string muiPath, string brand, out int stringChanges)
        {
            stringChanges = 0;
            if (!File.Exists(muiPath)) return false;
            PeFile pe = LoadPe(muiPath);
            int blocks = 0;
            foreach (var t in pe.ResourceTree)
            {
                if (t.TypeKey.IsNamed || t.TypeKey.Id != 6) continue; // RT_STRING
                foreach (var n in t.Names)
                {
                    foreach (var l in n.Langs)
                    {
                        int pos = 0, ch = 0;
                        var strs = new string[16];
                        bool bad = false;
                        for (int i = 0; i < 16; i++)
                        {
                            if (pos + 2 > l.Data.Length) { strs[i] = ""; continue; }
                            ushort len = BitConverter.ToUInt16(l.Data, pos); pos += 2;
                            if (len > 0)
                            {
                                if (pos + len * 2 > l.Data.Length) { bad = true; break; }
                                string s = Encoding.Unicode.GetString(l.Data, pos, len * 2); pos += len * 2;
                                string r = ReplaceBrandText(s, brand);
                                if (r != s) { s = r; ch++; }
                                strs[i] = s;
                            }
                            else strs[i] = "";
                        }
                        if (!bad && ch > 0)
                        {
                            using (var ms = new MemoryStream())
                            using (var bw = new BinaryWriter(ms))
                            {
                                for (int i = 0; i < 16; i++)
                                {
                                    bw.Write((ushort)strs[i].Length);
                                    if (strs[i].Length > 0) bw.Write(Encoding.Unicode.GetBytes(strs[i]));
                                }
                                l.Data = ms.ToArray();
                            }
                            stringChanges += ch;
                            blocks++;
                        }
                    }
                }
            }
            if (blocks == 0) return false;
            string tmpOut = muiPath + ".mask_new";
            SavePe(pe, tmpOut);
            ReplaceSystemFileSafely(muiPath, tmpOut);
            return true;
        }

        // Universal Language-Independent Ownership + Full Control (*S-1-5-18 SYSTEM & *S-1-5-32-544 Administrators)
        // Works on French ("Administrateurs"), English ("Administrators"), German, Spanish, etc.!
        public static void TakeFullControlUniversal(string targetPath)
        {
            RunHidden("takeown.exe", "/F \"" + targetPath + "\" /A");
            RunHidden("icacls.exe", "\"" + targetPath + "\" /grant *S-1-5-18:F /grant *S-1-5-32-544:F /C /Q");
            string dir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(dir))
            {
                RunHidden("takeown.exe", "/F \"" + dir + "\" /A");
                RunHidden("icacls.exe", "\"" + dir + "\" /grant *S-1-5-18:F /grant *S-1-5-32-544:F /C /Q");
            }
        }

        private static void ReplaceSystemFileSafely(string targetPath, string newTempFile)
        {
            TakeFullControlUniversal(targetPath);
            try
            {
                var attrs = File.GetAttributes(targetPath);
                if ((attrs & FileAttributes.ReadOnly) != 0)
                    File.SetAttributes(targetPath, attrs & ~FileAttributes.ReadOnly);
            }
            catch { }

            string bakPath = targetPath + ".ms_orig_" + DateTime.Now.ToString("yyyyMMddHHmmss") + ".bak";
            // Clean up old .bak files first (best effort)
            try
            {
                string dir = Path.GetDirectoryName(targetPath);
                string fn = Path.GetFileName(targetPath);
                foreach (string old in Directory.GetFiles(dir, fn + ".ms_orig*.bak"))
                    try { File.Delete(old); } catch { }
            }
            catch { }

            // Atomic rename-swap works even if another process mapped the old DLL!
            File.Move(targetPath, bakPath);
            File.Move(newTempFile, targetPath);
        }

        // Full in-place repair of Windows winver/Branding DLLs + MUI files after ANY Windows Cumulative Update!
        public static int RepairAllBrandingInPlace(Action<string> log)
        {
            Action<string> emit = s => { if (log != null) log(s); };
            int totalRepaired = 0;

            var basebrdMap = new Dictionary<uint, string>
            {
                { 123, "basebrd_123.png" }, { 124, "basebrd_124.png" },
                { 1123, "basebrd_1123.png" }, { 1124, "basebrd_1124.png" },
                { 2123, "basebrd_2123.png" }, { 2124, "basebrd_2124.png" }
            };
            var shellbrdMap = new Dictionary<uint, string>
            {
                { 1100, "shellbrd_1100.png" }, { 1110, "shellbrd_1110.png" },
                { 2100, "shellbrd_2100.png" }, { 2110, "shellbrd_2110.png" },
                { 3100, "shellbrd_3100.png" }, { 3110, "shellbrd_3110.png" }
            };

            try
            {
                int c;
                if (PatchBrandingImages(@"C:\Windows\Branding\Basebrd\basebrd.dll", basebrdMap, out c))
                {
                    emit("  [Branding] ✔ basebrd.dll re-patché en direct (" + c + " bannières MASK 11 by Sirch) !");
                    totalRepaired++;
                }
            }
            catch (Exception ex) { emit("  [Branding] basebrd.dll : " + ex.Message); }

            try
            {
                int c;
                if (PatchBrandingImages(@"C:\Windows\Branding\ShellBrd\shellbrd.dll", shellbrdMap, out c))
                {
                    emit("  [Branding] ✔ shellbrd.dll re-patché en direct (" + c + " bannières MASK 11) !");
                    totalRepaired++;
                }
            }
            catch (Exception ex) { emit("  [Branding] shellbrd.dll : " + ex.Message); }

            // Re-patch ALL language MUIs of basebrd.dll.mui & winver.exe.mui (fr-FR, en-US, etc.!)
            foreach (string rootDir in new[] { @"C:\Windows\Branding\Basebrd", @"C:\Windows\System32" })
            {
                string targetName = rootDir.EndsWith("Basebrd") ? "basebrd.dll.mui" : "winver.exe.mui";
                try
                {
                    if (!Directory.Exists(rootDir)) continue;
                    foreach (string sub in Directory.GetDirectories(rootDir))
                    {
                        string mui = Path.Combine(sub, targetName);
                        if (!File.Exists(mui)) continue;
                        try
                        {
                            int sc;
                            if (PatchMuiStrings(mui, "MASK 11", out sc))
                            {
                                emit("  [Branding] ✔ " + Path.GetFileName(sub) + "\\" + targetName + " re-patché (" + sc + " textes -> MASK 11) !");
                                totalRepaired++;
                            }
                        }
                        catch (Exception ex) { emit("  [Branding] " + targetName + " : " + ex.Message); }
                    }
                }
                catch { }
            }

            return totalRepaired;
        }

        private static int RunHidden(string exe, string args)
        {
            try
            {
                var psi = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
                using (var p = Process.Start(psi)) { p.WaitForExit(15000); return p.ExitCode; }
            }
            catch { return -1; }
        }
    }
}
