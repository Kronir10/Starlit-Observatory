// Starlit Observatory - whose signature a file carries. Windows gives the answer; this only asks, and never changes a file.
// Most of Windows' own files have no signature inside them. Theirs are in catalogs: signed lists of the fingerprints of files. Both are looked at.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using System.Xml;
using Microsoft.Win32.SafeHandles;

namespace Observatory
{
    // Good: valid. Broken: the file was changed after it was signed. Distrusted: Windows has put the signer on its list of bad ones.
    // Expired and Unconfirmed: there is a signature, but not one Windows can vouch for. None: no signature at all. Unreadable, Missing: could not be looked at.
    public enum Trust { Good, Broken, Distrusted, Expired, Unconfirmed, None, Unreadable, Missing }
    public class Verdict { public Trust State; public string Company = ""; public int Code; public bool Package; }

    public class Signature : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct Data { public int Size; public IntPtr Policy, Client; public int Ui, Revocation, Choice; public IntPtr What; public int Action; public IntPtr State, Url; public int Flags, Context; public IntPtr Settings; }
        [StructLayout(LayoutKind.Sequential)] struct AFile { public int Size; public IntPtr Path, Handle, Subject; }
        [StructLayout(LayoutKind.Sequential)] struct ACatalog { public int Size, Version; public IntPtr Catalog, Tag, Member, Handle, Hash; public int HashSize; public IntPtr Context, Admin; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Info { public int Size; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string File; }
        [DllImport("wintrust.dll")] static extern int WinVerifyTrust(IntPtr window, ref Guid action, ref Data d);
        [DllImport("wintrust.dll")] static extern IntPtr WTHelperProvDataFromStateData(IntPtr state);
        [DllImport("wintrust.dll")] static extern IntPtr WTHelperGetProvSignerFromChain(IntPtr data, int signer, bool counter, int index);
        [DllImport("wintrust.dll")] static extern IntPtr WTHelperGetProvCertFromChain(IntPtr signer, int index);
        [DllImport("wintrust.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CryptCATAdminAcquireContext2(out IntPtr admin, IntPtr subsystem, string hash, IntPtr policy, int flags);
        [DllImport("wintrust.dll")] static extern bool CryptCATAdminReleaseContext(IntPtr admin, int flags);
        [DllImport("wintrust.dll", SetLastError = true)] static extern bool CryptCATAdminCalcHashFromFileHandle2(IntPtr admin, SafeFileHandle file, ref int size, byte[] hash, int flags);
        [DllImport("wintrust.dll")] static extern IntPtr CryptCATAdminEnumCatalogFromHash(IntPtr admin, byte[] hash, int size, int flags, ref IntPtr before);
        [DllImport("wintrust.dll")] static extern bool CryptCATAdminReleaseCatalogContext(IntPtr admin, IntPtr catalog, int flags);
        [DllImport("wintrust.dll", CharSet = CharSet.Unicode)] static extern bool CryptCATCatalogInfoFromContext(IntPtr catalog, ref Info i, int flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint how, uint flags, IntPtr template);
        const int CacheOnly = 0x1000, NoRevocation = 0x10, NoOldHashes = 0x2000; readonly IntPtr[] admins = new IntPtr[2];

        public Signature() { try { if (!CryptCATAdminAcquireContext2(out admins[0], IntPtr.Zero, "SHA256", IntPtr.Zero, 0)) admins[0] = IntPtr.Zero; if (!CryptCATAdminAcquireContext2(out admins[1], IntPtr.Zero, "SHA1", IntPtr.Zero, 0)) admins[1] = IntPtr.Zero; } catch (EntryPointNotFoundException) { } }        // older drivers are in catalogs that still use SHA1
        public void Dispose() { for (int i = 0; i < 2; i++) if (admins[i] != IntPtr.Zero) { CryptCATAdminReleaseContext(admins[i], 0); admins[i] = IntPtr.Zero; } }

        // The part of a path that Windows can open. Paths it gives for drives without a letter start with \Device\.
        public static string Openable(string path) { return path.StartsWith("\\Device\\", StringComparison.OrdinalIgnoreCase) ? "\\\\?\\GLOBALROOT" + path : path; }

        public Verdict Of(string path)
        {
            using (SafeFileHandle f = CreateFileW(Openable(path), 0x80000000, 7, IntPtr.Zero, 3, 0x08000000, IntPtr.Zero))        // shared with everybody, so nothing is ever kept from running or updating
            {
                if (f.IsInvalid) { int e = Marshal.GetLastWin32Error(); return new Verdict { State = e == 2 || e == 3 ? Trust.Missing : Trust.Unreadable, Code = e }; }
                Verdict own = Embedded(path, f, NoRevocation | NoOldHashes | CacheOnly); if (own.State == Trust.Good) return own;
                if (own.State == Trust.Unconfirmed) { Verdict again = Embedded(path, f, NoRevocation | NoOldHashes); if (again.State == Trust.Good) return again; own = again; }        // Windows fetches the certificates of less common companies only when they are first needed
                Verdict listed = Listed(path, f); if (listed != null && (listed.State == Trust.Good || own.State == Trust.None)) return listed; if (own.State == Trust.None && Packaged(path)) return Package(path); return own;
            }
        }

        static Verdict Embedded(string path, SafeFileHandle f, int flags)
        {
            IntPtr name = Marshal.StringToHGlobalUni(Openable(path)), what = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(AFile)));
            try { Marshal.StructureToPtr(new AFile { Size = Marshal.SizeOf(typeof(AFile)), Path = name, Handle = f.DangerousGetHandle() }, what, false); return Ask(1, what, flags); } finally { Marshal.FreeHGlobal(what); Marshal.FreeHGlobal(name); }
        }

        Verdict Listed(string path, SafeFileHandle f)        // null when no catalog lists this file
        {
            Verdict best = null;
            foreach (IntPtr admin in admins)
            {
                if (admin == IntPtr.Zero) continue; int size = 64; byte[] hash = new byte[64]; if (!CryptCATAdminCalcHashFromFileHandle2(admin, f, ref size, hash, 0) || size <= 0) continue; Array.Resize(ref hash, size);
                IntPtr before = IntPtr.Zero, catalog = CryptCATAdminEnumCatalogFromHash(admin, hash, size, 0, ref before);
                for (int tries = 0; catalog != IntPtr.Zero && tries < 20; tries++)
                {
                    Info i = new Info { Size = Marshal.SizeOf(typeof(Info)) }; Verdict v = CryptCATCatalogInfoFromContext(catalog, ref i, 0) && !string.IsNullOrEmpty(i.File) ? InCatalog(path, f, i.File, hash, admin) : null;
                    if (v != null && (best == null || v.State == Trust.Good)) best = v; if (v != null && v.State == Trust.Good) { CryptCATAdminReleaseCatalogContext(admin, catalog, 0); return v; }
                    before = catalog; catalog = CryptCATAdminEnumCatalogFromHash(admin, hash, size, 0, ref before);        // this gives the one before back to Windows
                }
            }
            return best;
        }
        static Verdict InCatalog(string path, SafeFileHandle f, string catalog, byte[] hash, IntPtr admin)
        {
            IntPtr cat = Marshal.StringToHGlobalUni(catalog), tag = Marshal.StringToHGlobalUni(BitConverter.ToString(hash).Replace("-", "")), name = Marshal.StringToHGlobalUni(Openable(path)), h = Marshal.AllocHGlobal(hash.Length), what = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(ACatalog)));
            try { Marshal.Copy(hash, 0, h, hash.Length); Marshal.StructureToPtr(new ACatalog { Size = Marshal.SizeOf(typeof(ACatalog)), Catalog = cat, Tag = tag, Member = name, Handle = f.DangerousGetHandle(), Hash = h, HashSize = hash.Length, Admin = admin }, what, false); return Ask(2, what, NoRevocation | CacheOnly); }
            finally { foreach (IntPtr p in new IntPtr[] { what, h, name, tag, cat }) Marshal.FreeHGlobal(p); }
        }

        static Verdict Ask(int kind, IntPtr what, int flags)
        {
            Guid action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE"); Data d = new Data { Size = Marshal.SizeOf(typeof(Data)), Ui = 2, Choice = kind, What = what, Action = 1, Flags = flags };
            int code = WinVerifyTrust(new IntPtr(-1), ref action, ref d); Verdict v = new Verdict { Code = code, State = Meaning(code) };
            try { if (v.State != Trust.None) v.Company = Signer(d.State); } finally { d.Action = 2; WinVerifyTrust(new IntPtr(-1), ref action, ref d); } return v;
        }
        public static Trust Meaning(int code)
        {
            switch (unchecked((uint)code))
            {
                case 0: return Trust.Good;
                case 0x80096010: return Trust.Broken;                                                                        // the contents don't match the signature
                case 0x800B010C: case 0x800B0111: return Trust.Distrusted;
                case 0x800B0101: return Trust.Expired;
                case 0x800B0100: case 0x800B0001: case 0x800B0002: case 0x800B0003: return Trust.None;                       // no signature, or a kind of file that can't have one
                default: return Trust.Unconfirmed;
            }
        }
        static string Signer(IntPtr state)
        {
            if (state == IntPtr.Zero) return ""; IntPtr data = WTHelperProvDataFromStateData(state), signer = data == IntPtr.Zero ? IntPtr.Zero : WTHelperGetProvSignerFromChain(data, 0, false, 0), cert = signer == IntPtr.Zero ? IntPtr.Zero : WTHelperGetProvCertFromChain(signer, 0); IntPtr context = cert == IntPtr.Zero ? IntPtr.Zero : Marshal.ReadIntPtr(cert, 8); if (context == IntPtr.Zero) return "";
            byte[] raw = new byte[Marshal.ReadInt32(context, 16)]; Marshal.Copy(Marshal.ReadIntPtr(context, 8), raw, 0, raw.Length);
            try { X509Certificate2 c = new X509Certificate2(raw); return Company(c.SubjectName.Decode(X500DistinguishedNameFlags.UseNewLines | X500DistinguishedNameFlags.DoNotUseQuotes)); } catch (CryptographicException) { return ""; }
        }

        // "CN=NVIDIA Corporation\r\nO=NVIDIA Corporation\r\n..." becomes "NVIDIA".
        public static string Company(string subject)
        {
            string o = null, cn = null; foreach (string l in subject.Split('\r', '\n')) { string t = l.Trim(); if (o == null && t.StartsWith("O=")) o = t.Substring(2); else if (cn == null && t.StartsWith("CN=")) cn = t.Substring(3); } if (o == "Open Source Developer" && !string.IsNullOrEmpty(cn)) { o = null; if (cn.StartsWith("Open Source Developer, ")) cn = cn.Substring(23); } return Short(string.IsNullOrEmpty(o) ? cn ?? "" : o);
        }
        static readonly Regex Tail = new Regex(@"[\s,]+(incorporated|inc|corporation|corp|company|co|pbc|llc|l\.l\.c|limited|ltd|gmbh|ag|se|kg|sa|s\.a|sas|s\.a\.s|srl|s\.r\.l|ab|a/s|aps|bv|b\.v|nv|n\.v|oy|plc|pty|s\.r\.o|a\.s|spa|s\.p\.a|sp\. z o\.o|&)\.?$", RegexOptions.IgnoreCase);
        public static string Short(string name) { string s = name.Trim().Trim('"').Trim(); while (true) { string t = Tail.Replace(s, "").TrimEnd(' ', ','); if (t.Length == 0 || t == s) return s; s = t; } }

        // ---- apps from the Microsoft Store. Windows checks these as a package, when it installs them and again when they start, and keeps the folder to itself, so the files inside often have no signature of their own.
        static readonly string Store = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps") + "\\";
        static bool Packaged(string path) { return path.StartsWith(Store, StringComparison.OrdinalIgnoreCase) && path.IndexOf('\\', Store.Length) > 0; }
        static Verdict Package(string path)
        {
            string folder = path.Substring(0, path.IndexOf('\\', Store.Length)), name = folder.Substring(Store.Length), said = null;
            if (!name.EndsWith("_8wekyb3d8bbwe") && !name.EndsWith("_cw5n1h2txyewy")) try { XmlDocument x = new XmlDocument { XmlResolver = null }; x.Load(Path.Combine(folder, "AppxManifest.xml")); XmlNodeList n = x.GetElementsByTagName("PublisherDisplayName"); if (n.Count > 0) said = n[0].InnerText.Trim(); } catch (Exception) { }
            else said = "Microsoft"; return new Verdict { State = Trust.Good, Package = true, Company = Maker(name, said) };
        }
        public static string Maker(string package, string said) { if (!string.IsNullOrEmpty(said) && !said.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase)) return Short(said); string s = package.Split('_')[0]; int dot = s.IndexOf('.'); s = dot > 0 ? s.Substring(0, dot) : s; return Regex.IsMatch(s, "^[0-9]+") ? "Store apps" : s; }        // some makers are only a number there
    }
}
