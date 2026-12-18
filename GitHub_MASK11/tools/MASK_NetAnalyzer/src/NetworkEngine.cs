using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace MaskNetAnalyzer
{
    public class SystemSnapshot
    {
        public string OsProductName;
        public string OsDisplayVersion;
        public string OsBuild;
        public bool IsMask11;
        public double TotalRamGb;
        public double UsedRamGb;
        public double UsedRamPercent;
        public int RunningProcessCount;
        public int RunningServiceCount;
        public int HostsBlockedCount;
        public bool IsAdmin;
    }

    public class NetworkEngine : IDisposable
    {
        // =====================================================================
        // Win32 Native APIs: iphlpapi.dll (TCP/UDP Tables + EStats), dnsapi.dll, kernel32.dll, advapi32.dll (ETW)
        // =====================================================================
        private const int AF_INET = 2;
        private const int AF_INET6 = 23;
        private const int TCP_TABLE_OWNER_PID_ALL = 5;
        private const int UDP_TABLE_OWNER_PID = 1;

        [StructLayout(LayoutKind.Sequential)]
        private struct MIB_TCPROW_OWNER_PID
        {
            public uint state;
            public uint localAddr;
            public uint localPort;
            public uint remoteAddr;
            public uint remotePort;
            public int owningPid;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MIB_TCP6ROW_OWNER_PID
        {
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)] public byte[] localAddr;
            public uint localScopeId;
            public uint localPort;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)] public byte[] remoteAddr;
            public uint remoteScopeId;
            public uint remotePort;
            public uint state;
            public int owningPid;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MIB_UDPROW_OWNER_PID
        {
            public uint localAddr;
            public uint localPort;
            public int owningPid;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MIB_TCPROW
        {
            public uint state;
            public uint localAddr;
            public uint localPort;
            public uint remoteAddr;
            public uint remotePort;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TCP_ESTATS_DATA_RW_v0
        {
            public byte EnableCollection;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TCP_ESTATS_DATA_ROD_v0
        {
            public ulong DataBytesOut;
            public ulong DataSegsOut;
            public ulong DataBytesIn;
            public ulong DataSegsIn;
            public ulong SegsOut;
            public ulong SegsIn;
            public uint SoftErrors;
            public uint SoftErrorReason;
            public uint SndUna;
            public uint SndNxt;
            public uint SndMax;
            public ulong ThruBytesAcked;
            public uint RcvNxt;
            public ulong ThruBytesReceived;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DNS_CACHE_ENTRY
        {
            public IntPtr pNext;
            public IntPtr pszName;
            public ushort wType;
            public ushort wDataLength;
            public uint dwFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("iphlpapi.dll", SetLastError = true)]
        private static extern uint GetExtendedTcpTable(IntPtr pTcpTable, ref int dwOutBufLen, bool sort, int ipVersion, int tblClass, uint reserved);

        [DllImport("iphlpapi.dll", SetLastError = true)]
        private static extern uint GetExtendedUdpTable(IntPtr pUdpTable, ref int dwOutBufLen, bool sort, int ipVersion, int tblClass, uint reserved);

        [DllImport("iphlpapi.dll", SetLastError = true)]
        private static extern uint SetPerTcpConnectionEStats(ref MIB_TCPROW row, int estatsType, ref TCP_ESTATS_DATA_RW_v0 rw, uint rwVersion, uint rwSize, uint offset);

        [DllImport("iphlpapi.dll", SetLastError = true)]
        private static extern uint GetPerTcpConnectionEStats(ref MIB_TCPROW row, int estatsType, IntPtr rw, uint rwVersion, uint rwSize, IntPtr ros, uint rosVersion, uint rosSize, ref TCP_ESTATS_DATA_ROD_v0 rod, uint rodVersion, uint rodSize);

        [DllImport("dnsapi.dll", EntryPoint = "DnsGetCacheDataTable", CharSet = CharSet.Unicode)]
        private static extern int DnsGetCacheDataTable(out IntPtr entry);

        [DllImport("dnsapi.dll", EntryPoint = "DnsQuery_W", CharSet = CharSet.Unicode)]
        private static extern int DnsQuery_W(string pszName, ushort wType, uint options, IntPtr pExtra, out IntPtr ppQueryResults, IntPtr pReserved);

        [DllImport("dnsapi.dll")]
        private static extern void DnsRecordListFree(IntPtr pRecordList, int freeType);

        [DllImport("dnsapi.dll")]
        private static extern void DnsFree(IntPtr pData, int freeType);

        [StructLayout(LayoutKind.Sequential)]
        private struct DNS_RECORD_HEADER
        {
            public IntPtr pNext;
            public IntPtr pName;
            public ushort wType;
            public ushort wDataLength;
            public uint flags;
            public uint dwTtl;
            public uint dwReserved;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        // =====================================================================
        // Real-Time ETW Native Declarations (Admin mode: live DNS queries + exact Kernel TCP/UDP bytes!)
        // =====================================================================
        private const string ETW_SESSION_NAME = "MASK11_NetAnalyzer_Session";
        private static readonly Guid GUID_DNS_CLIENT = new Guid("1C95126E-7EEA-49A9-A3FE-A378B03DDB4D");
        private static readonly Guid GUID_KERNEL_NET = new Guid("7DD42A49-5329-4832-8DFD-43D979153A88");

        [StructLayout(LayoutKind.Sequential)]
        private struct WNODE_HEADER
        {
            public uint BufferSize;
            public uint ProviderId;
            public ulong HistoricalContext;
            public long TimeStamp;
            public Guid Guid;
            public uint ClientContext;
            public uint Flags;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct EVENT_TRACE_PROPERTIES
        {
            public WNODE_HEADER Wnode;
            public uint BufferSize;
            public uint MinimumBuffers;
            public uint MaximumBuffers;
            public uint MaximumFileSize;
            public uint LogFileMode;
            public uint FlushTimer;
            public uint EnableFlags;
            public int AgeLimit;
            public uint NumberOfBuffers;
            public uint FreeBuffers;
            public uint EventsLost;
            public uint BuffersWritten;
            public uint LogBuffersLost;
            public uint RealTimeBuffersLost;
            public IntPtr LoggerThreadId;
            public uint LogFileNameOffset;
            public uint LoggerNameOffset;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct EVENT_DESCRIPTOR
        {
            public ushort Id;
            public byte Version;
            public byte Channel;
            public byte Level;
            public byte Opcode;
            public ushort Task;
            public ulong Keyword;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct EVENT_HEADER
        {
            public ushort Size;
            public ushort HeaderType;
            public ushort Flags;
            public ushort EventProperty;
            public uint ThreadId;
            public uint ProcessId;
            public long TimeStamp;
            public Guid ProviderId;
            public EVENT_DESCRIPTOR EventDescriptor;
            public ulong ProcessorTime;
            public Guid ActivityId;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ETW_BUFFER_CONTEXT
        {
            public byte ProcessorNumber;
            public byte Alignment;
            public ushort LoggerId;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct EVENT_RECORD
        {
            public EVENT_HEADER EventHeader;
            public ETW_BUFFER_CONTEXT BufferContext;
            public ushort ExtendedDataCount;
            public ushort UserDataLength;
            public IntPtr ExtendedData;
            public IntPtr UserData;
            public IntPtr UserContext;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SYSTEMTIME
        {
            public ushort Year, Month, DayOfWeek, Day, Hour, Minute, Second, Milliseconds;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct TIME_ZONE_INFORMATION
        {
            public int Bias;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string StandardName;
            public SYSTEMTIME StandardDate;
            public int StandardBias;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DaylightName;
            public SYSTEMTIME DaylightDate;
            public int DaylightBias;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TRACE_LOGFILE_HEADER
        {
            public uint BufferSize;
            public uint Version;
            public uint ProviderVersion;
            public uint NumberOfProcessors;
            public long EndTime;
            public uint TimerResolution;
            public uint MaximumFileSize;
            public uint LogFileMode;
            public uint BuffersWritten;
            public Guid LogInstanceGuid;
            public IntPtr LoggerName;
            public IntPtr LogFileName;
            public TIME_ZONE_INFORMATION TimeZone;
            public long BootTime;
            public long PerfFreq;
            public long StartTime;
            public uint ReservedFlags;
            public uint BuffersLost;
        }

        private delegate void EventRecordCallback(ref EVENT_RECORD eventRecord);
        private delegate uint BufferCallback(IntPtr logfile);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct EVENT_TRACE_LOGFILEW
        {
            [MarshalAs(UnmanagedType.LPWStr)] public string LogFileName;
            [MarshalAs(UnmanagedType.LPWStr)] public string LoggerName;
            public long CurrentTime;
            public uint BuffersRead;
            public uint ProcessTraceMode;
            // EVENT_TRACE CurrentEvent (88 bytes on x64/x86 union padding - use raw byte array!)
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 88)] public byte[] CurrentEvent;
            public TRACE_LOGFILE_HEADER LogfileHeader;
            public BufferCallback BufferCallback;
            public uint BufferSize;
            public uint Filled;
            public uint EventsLost;
            public EventRecordCallback EventRecordCallback;
            public uint IsKernelTrace;
            public IntPtr Context;
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern uint StartTraceW(out ulong sessionHandle, string sessionName, IntPtr properties);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern uint ControlTraceW(ulong sessionHandle, string sessionName, IntPtr properties, uint controlCode);

        [DllImport("advapi32.dll")]
        private static extern uint EnableTraceEx2(ulong traceHandle, ref Guid providerId, uint controlCode, byte level, ulong matchAnyKeyword, ulong matchAllKeyword, uint timeout, IntPtr enableParameters);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern ulong OpenTraceW(ref EVENT_TRACE_LOGFILEW logfile);

        [DllImport("advapi32.dll")]
        private static extern uint ProcessTrace(ulong[] handleArray, uint handleCount, IntPtr startTime, IntPtr endTime);

        [DllImport("advapi32.dll")]
        private static extern uint CloseTrace(ulong traceHandle);

        // =====================================================================
        // Engine State
        // =====================================================================
        private readonly ConcurrentDictionary<string, ConnectionRecord> _records = new ConcurrentDictionary<string, ConnectionRecord>(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, string> _ipToDomain = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<int, Tuple<string, string>> _pidCache = new ConcurrentDictionary<int, Tuple<string, string>>();
        private readonly ConcurrentDictionary<string, Tuple<ulong, ulong>> _estatsBaseline = new ConcurrentDictionary<string, Tuple<ulong, ulong>>();
        private readonly ConcurrentDictionary<string, bool> _rdnsPending = new ConcurrentDictionary<string, bool>();
        private readonly HashSet<string> _hostsBlockedDomains = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly object _recordLock = new object();
        private readonly int _selfPid = Process.GetCurrentProcess().Id;

        private volatile bool _running;
        private Thread _pollThread;
        private Thread _etwThread;
        private ulong _etwSessionHandle;
        private ulong _etwTraceHandle;
        private EventRecordCallback _etwCallbackKeepAlive;

        public bool IsAdmin { get; private set; }
        public bool EtwActive { get; private set; }
        public string EtwStatusMessage { get; private set; }
        public bool IsCapturing { get { return _running; } }
        public DateTime CaptureStartUtc { get; private set; }

        private long _nicStartSent;
        private long _nicStartRecv;

        public NetworkEngine()
        {
            IsAdmin = CheckIsAdmin();
            EtwStatusMessage = IsAdmin ? "Prêt (Mode Admin ETW Kernel)" : "Mode Standard (DNS Cache + Tables TCP/UDP)";
            LoadHostsBlockedDomains();
        }

        public static bool CheckIsAdmin()
        {
            try
            {
                using (var id = WindowsIdentity.GetCurrent())
                {
                    var p = new WindowsPrincipal(id);
                    return p.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch { return false; }
        }

        private void LoadHostsBlockedDomains()
        {
            _hostsBlockedDomains.Clear();
            try
            {
                string hp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"drivers\etc\hosts");
                if (!File.Exists(hp)) return;
                foreach (string rawLine in File.ReadAllLines(hp))
                {
                    string line = rawLine.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    int cIdx = line.IndexOf('#');
                    if (cIdx > 0) line = line.Substring(0, cIdx).Trim();
                    string[] parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 2 && (parts[0] == "0.0.0.0" || parts[0] == "127.0.0.1"))
                    {
                        for (int i = 1; i < parts.Length; i++)
                        {
                            string dom = parts[i].Trim().ToLowerInvariant();
                            if (dom != "localhost" && dom.Contains("."))
                                _hostsBlockedDomains.Add(dom);
                        }
                    }
                }
            }
            catch { }
        }

        public SystemSnapshot GetSystemSnapshot()
        {
            var snap = new SystemSnapshot();
            snap.IsAdmin = IsAdmin;
            snap.HostsBlockedCount = _hostsBlockedDomains.Count;

            try
            {
                using (var rk = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    if (rk != null)
                    {
                        snap.OsProductName = (rk.GetValue("ProductName") ?? "Windows 11").ToString();
                        snap.OsDisplayVersion = (rk.GetValue("DisplayVersion") ?? "").ToString();
                        string b = (rk.GetValue("CurrentBuildNumber") ?? rk.GetValue("CurrentBuild") ?? "").ToString();
                        int buildNum = 0;
                        int.TryParse(b, out buildNum);
                        if (buildNum >= 22000 && snap.OsProductName.StartsWith("Windows 10", StringComparison.OrdinalIgnoreCase))
                            snap.OsProductName = "Windows 11" + snap.OsProductName.Substring(10);
                        object ubr = rk.GetValue("UBR");
                        snap.OsBuild = ubr != null ? (b + "." + ubr.ToString()) : b;
                    }
                }
                using (var sirchKey = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Sirch\MASK11"))
                {
                    if (sirchKey != null) snap.IsMask11 = true;
                }
                if ((snap.OsProductName ?? "").IndexOf("MASK 11", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (snap.OsDisplayVersion ?? "").IndexOf("MASK 11", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    snap.IsMask11 = true;
                }
            }
            catch { }

            try
            {
                var ms = new MEMORYSTATUSEX();
                ms.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
                if (GlobalMemoryStatusEx(ref ms))
                {
                    snap.TotalRamGb = Math.Round(ms.ullTotalPhys / (1024.0 * 1024.0 * 1024.0), 2);
                    double used = (ms.ullTotalPhys - ms.ullAvailPhys) / (1024.0 * 1024.0 * 1024.0);
                    snap.UsedRamGb = Math.Round(used, 2);
                    snap.UsedRamPercent = Math.Round((used / Math.Max(0.1, snap.TotalRamGb)) * 100.0, 1);
                }
            }
            catch { }

            try { snap.RunningProcessCount = Process.GetProcesses().Length; } catch { }
            try
            {
                int runningSvcs = 0;
                foreach (var sc in ServiceController.GetServices())
                {
                    if (sc.Status == ServiceControllerStatus.Running) runningSvcs++;
                    sc.Dispose();
                }
                snap.RunningServiceCount = runningSvcs;
            }
            catch { }

            return snap;
        }

        private void GetTotalNicBytes(out long sent, out long recv)
        {
            sent = 0; recv = 0;
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    var stats = ni.GetIPStatistics();
                    sent += stats.BytesSent;
                    recv += stats.BytesReceived;
                }
            }
            catch { }
        }

        public void StartCapture()
        {
            if (_running) return;
            _records.Clear();
            _estatsBaseline.Clear();
            _pidCache.Clear();
            LoadHostsBlockedDomains();
            CaptureStartUtc = DateTime.UtcNow;
            GetTotalNicBytes(out _nicStartSent, out _nicStartRecv);
            _running = true;

            // Pre-seed IP->Domain map from live Windows DNS cache immediately
            RefreshDnsCacheMap();

            // Start real-time ETW kernel trace if running as Admin
            if (IsAdmin)
            {
                StartEtwSession();
            }

            // High-frequency 250ms poller (works both Standard & Admin, enriches ports/process/EStats)
            _pollThread = new Thread(PollLoop);
            _pollThread.IsBackground = true;
            _pollThread.Start();
        }

        public void StopCapture()
        {
            if (!_running) return;
            _running = false;
            StopEtwSession();
            try { if (_pollThread != null && _pollThread.IsAlive) _pollThread.Join(1200); } catch { }
        }

        private void PollLoop()
        {
            int tick = 0;
            while (_running)
            {
                try
                {
                    if (tick % 4 == 0) RefreshDnsCacheMap(); // every ~1s
                    PollTcpIPv4();
                    PollTcpIPv6();
                    PollUdpIPv4();
                    tick++;
                }
                catch { }
                Thread.Sleep(250);
            }
        }

        // =====================================================================
        // ETW Kernel Session (Admin): DNS-Client (Event 3006/3008/3020) + Kernel-Network (TCP/UDP Send/Recv)
        // =====================================================================
        private IntPtr AllocTraceProperties(out uint totalSize)
        {
            int structSize = Marshal.SizeOf(typeof(EVENT_TRACE_PROPERTIES));
            int nameBytes = (ETW_SESSION_NAME.Length + 1) * 2;
            totalSize = (uint)(structSize + nameBytes + 64);
            IntPtr ptr = Marshal.AllocHGlobal((int)totalSize);
            for (int i = 0; i < totalSize; i++) Marshal.WriteByte(ptr, i, 0);

            var props = new EVENT_TRACE_PROPERTIES();
            props.Wnode.BufferSize = totalSize;
            props.Wnode.Flags = 0x00020000; // WNODE_FLAG_TRACED_GUID
            props.Wnode.ClientContext = 1;  // QPC clock
            props.LogFileMode = 0x00000100; // EVENT_TRACE_REAL_TIME_MODE
            props.BufferSize = 64;
            props.MinimumBuffers = 4;
            props.MaximumBuffers = 32;
            props.FlushTimer = 1;
            props.LoggerNameOffset = (uint)structSize;
            Marshal.StructureToPtr(props, ptr, false);
            return ptr;
        }

        private void StartEtwSession()
        {
            try
            {
                // Clean up any leftover session with same name
                uint szStop;
                IntPtr pStop = AllocTraceProperties(out szStop);
                ControlTraceW(0, ETW_SESSION_NAME, pStop, 1); // EVENT_TRACE_CONTROL_STOP
                Marshal.FreeHGlobal(pStop);

                uint sz;
                IntPtr pProps = AllocTraceProperties(out sz);
                uint rc = StartTraceW(out _etwSessionHandle, ETW_SESSION_NAME, pProps);
                Marshal.FreeHGlobal(pProps);
                if (rc != 0)
                {
                    EtwActive = false;
                    EtwStatusMessage = "ETW indisponible (code " + rc + "), mode polling actif";
                    return;
                }

                // Enable DNS-Client + Kernel-Network providers
                Guid gDns = GUID_DNS_CLIENT;
                Guid gNet = GUID_KERNEL_NET;
                EnableTraceEx2(_etwSessionHandle, ref gDns, 1, 4, ulong.MaxValue, 0, 0, IntPtr.Zero);
                EnableTraceEx2(_etwSessionHandle, ref gNet, 1, 4, 0xFFFFFFFF, 0, 0, IntPtr.Zero);

                _etwCallbackKeepAlive = OnEtwEventRecord;
                var logFile = new EVENT_TRACE_LOGFILEW();
                logFile.LoggerName = ETW_SESSION_NAME;
                logFile.ProcessTraceMode = 0x00000100 | 0x10000000; // REAL_TIME_MODE | EVENT_RECORD
                logFile.CurrentEvent = new byte[88];
                logFile.EventRecordCallback = _etwCallbackKeepAlive;

                _etwTraceHandle = OpenTraceW(ref logFile);
                if (_etwTraceHandle == ulong.MaxValue || _etwTraceHandle == 0)
                {
                    EtwActive = false;
                    EtwStatusMessage = "OpenTraceW échoué, mode polling actif";
                    return;
                }

                EtwActive = true;
                EtwStatusMessage = "ETW KERNEL ACTIF (DNS + TCP/UDP Temps Réel)";
                _etwThread = new Thread(() =>
                {
                    try { ProcessTrace(new[] { _etwTraceHandle }, 1, IntPtr.Zero, IntPtr.Zero); }
                    catch { }
                });
                _etwThread.IsBackground = true;
                _etwThread.Start();
            }
            catch (Exception ex)
            {
                EtwActive = false;
                EtwStatusMessage = "Mode Polling (" + ex.Message + ")";
            }
        }

        private void StopEtwSession()
        {
            try
            {
                if (_etwTraceHandle != 0 && _etwTraceHandle != ulong.MaxValue)
                {
                    CloseTrace(_etwTraceHandle);
                    _etwTraceHandle = 0;
                }
            }
            catch { }
            try
            {
                uint szStop;
                IntPtr pStop = AllocTraceProperties(out szStop);
                ControlTraceW(_etwSessionHandle, ETW_SESSION_NAME, pStop, 1);
                Marshal.FreeHGlobal(pStop);
                _etwSessionHandle = 0;
            }
            catch { }
            EtwActive = false;
        }

        private void OnEtwEventRecord(ref EVENT_RECORD ev)
        {
            if (!_running || ev.UserData == IntPtr.Zero || ev.UserDataLength == 0) return;
            try
            {
                Guid prov = ev.EventHeader.ProviderId;
                int pid = (int)ev.EventHeader.ProcessId;
                ushort evId = ev.EventHeader.EventDescriptor.Id;

                if (prov == GUID_DNS_CLIENT)
                {
                    // Event 3006 = Query initiated, 3008 = Query completed (QueryName UTF-16LE null-terminated at offset 0!)
                    if (evId == 3006 || evId == 3008 || evId == 3020)
                    {
                        byte[] buf = new byte[ev.UserDataLength];
                        Marshal.Copy(ev.UserData, buf, 0, buf.Length);
                        string domain = ReadNullTermUnicode(buf, 0);
                        if (!string.IsNullOrEmpty(domain) && domain.Contains(".") && domain.Length < 250)
                        {
                            domain = domain.TrimEnd('.').ToLowerInvariant();
                            // Parse any resolved IPv4/IPv6 results in Event 3008/3020 (semi-colon separated UTF-16 strings at end)
                            if (evId == 3008 || evId == 3020)
                            {
                                string fullText = Encoding.Unicode.GetString(buf);
                                ExtractIpsForDomain(fullText, domain);
                            }
                            bool blocked = _hostsBlockedDomains.Contains(domain);
                            UpsertRecord(pid, domain, blocked ? "0.0.0.0" : "", 53, "DNS", 0, 0, "ETW-DNS", blocked);
                        }
                    }
                }
                else if (prov == GUID_KERNEL_NET)
                {
                    // Microsoft-Windows-Kernel-Network:
                    // 10 = TcpSendIPv4, 11 = TcpRecvIPv4, 12 = TcpConnectIPv4, 42 = UdpSendIPv4, 43 = UdpRecvIPv4
                    // Layout for 10,11,42,43: PID(4), size(4), daddr(4), saddr(4), dport(2 BE), sport(2 BE) -> 20 bytes!
                    if ((evId == 10 || evId == 11 || evId == 42 || evId == 43) && ev.UserDataLength >= 20)
                    {
                        byte[] buf = new byte[20];
                        Marshal.Copy(ev.UserData, buf, 0, 20);
                        int evPid = BitConverter.ToInt32(buf, 0);
                        if (evPid > 0) pid = evPid;
                        uint size = BitConverter.ToUInt32(buf, 4);
                        string daddr = new IPAddress(new byte[] { buf[8], buf[9], buf[10], buf[11] }).ToString();
                        int dport = (buf[16] << 8) | buf[17];
                        bool isSend = (evId == 10 || evId == 42);
                        string proto = (evId == 10 || evId == 11) ? "TCP" : "UDP";

                        string dom = ResolveCachedDomain(daddr);
                        UpsertRecord(pid, dom, daddr, dport, proto, isSend ? size : 0, isSend ? 0 : size, "ETW-NET", false);
                    }
                    // IPv6 Send/Recv: 26=TcpSendIPv6, 27=TcpRecvIPv6, 58=UdpSendIPv6, 59=UdpRecvIPv6
                    // Layout: PID(4), size(4), daddr(16), saddr(16), dport(2 BE), sport(2 BE) -> 44 bytes!
                    else if ((evId == 26 || evId == 27 || evId == 58 || evId == 59) && ev.UserDataLength >= 44)
                    {
                        byte[] buf = new byte[44];
                        Marshal.Copy(ev.UserData, buf, 0, 44);
                        int evPid = BitConverter.ToInt32(buf, 0);
                        if (evPid > 0) pid = evPid;
                        uint size = BitConverter.ToUInt32(buf, 4);
                        byte[] ipBytes = new byte[16];
                        Array.Copy(buf, 8, ipBytes, 0, 16);
                        string daddr = new IPAddress(ipBytes).ToString();
                        int dport = (buf[40] << 8) | buf[41];
                        bool isSend = (evId == 26 || evId == 58);
                        string proto = (evId == 26 || evId == 27) ? "TCP6" : "UDP6";

                        string dom = ResolveCachedDomain(daddr);
                        UpsertRecord(pid, dom, daddr, dport, proto, isSend ? size : 0, isSend ? 0 : size, "ETW-NET", false);
                    }
                }
            }
            catch { }
        }

        private static string ReadNullTermUnicode(byte[] buf, int offset)
        {
            int end = offset;
            while (end + 1 < buf.Length)
            {
                if (buf[end] == 0 && buf[end + 1] == 0) break;
                end += 2;
            }
            if (end <= offset) return "";
            return Encoding.Unicode.GetString(buf, offset, end - offset);
        }

        private void ExtractIpsForDomain(string text, string domain)
        {
            if (string.IsNullOrEmpty(text)) return;
            foreach (string tok in text.Split(new[] { ';', '\0', ' ', ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string t = tok.Trim();
                if (t.StartsWith("type:", StringComparison.OrdinalIgnoreCase)) continue;
                IPAddress ip;
                if (IPAddress.TryParse(t, out ip))
                {
                    string s = ip.ToString();
                    if (!DomainClassifier.IsLocalAddress(s))
                        _ipToDomain[s] = domain;
                }
            }
        }

        // =====================================================================
        // Live DNS Resolver Cache & TCP/UDP Table Polling (Works WITHOUT Admin!)
        // =====================================================================
        private void RefreshDnsCacheMap()
        {
            try
            {
                IntPtr pEntry = IntPtr.Zero;
                int res = DnsGetCacheDataTable(out pEntry);
                if (res == 0 || pEntry == IntPtr.Zero) return;

                var names = new List<Tuple<string, ushort>>();
                IntPtr cur = pEntry;
                int guard = 0;
                while (cur != IntPtr.Zero && guard++ < 4000)
                {
                    var e = (DNS_CACHE_ENTRY)Marshal.PtrToStructure(cur, typeof(DNS_CACHE_ENTRY));
                    if (e.pszName != IntPtr.Zero && (e.wType == 1 || e.wType == 28 || e.wType == 5))
                    {
                        string name = Marshal.PtrToStringUni(e.pszName);
                        if (!string.IsNullOrEmpty(name) && name.Contains("."))
                            names.Add(Tuple.Create(name.ToLowerInvariant(), e.wType));
                    }
                    cur = e.pNext;
                }
                DnsFree(pEntry, 0);

                // Query local Windows DNS cache ONLY (DNS_QUERY_NO_WIRE_QUERY = 0x10 -> ZERO packets sent!)
                int hdrSize = Marshal.SizeOf(typeof(DNS_RECORD_HEADER));
                foreach (var item in names)
                {
                    string dom = item.Item1;
                    ushort qType = item.Item2 == 5 ? (ushort)1 : item.Item2;
                    if (_hostsBlockedDomains.Contains(dom)) continue;

                    IntPtr pRes = IntPtr.Zero;
                    if (DnsQuery_W(dom, qType, 0x00000010u, IntPtr.Zero, out pRes, IntPtr.Zero) == 0 && pRes != IntPtr.Zero)
                    {
                        try
                        {
                            IntPtr rCur = pRes;
                            int rGuard = 0;
                            while (rCur != IntPtr.Zero && rGuard++ < 32)
                            {
                                var hdr = (DNS_RECORD_HEADER)Marshal.PtrToStructure(rCur, typeof(DNS_RECORD_HEADER));
                                IntPtr dataPtr = IntPtr.Add(rCur, hdrSize);
                                string ip = null;
                                if (hdr.wType == 1 && hdr.wDataLength >= 4)
                                {
                                    uint v4 = (uint)Marshal.ReadInt32(dataPtr);
                                    ip = new IPAddress(v4).ToString();
                                }
                                else if (hdr.wType == 28 && hdr.wDataLength >= 16)
                                {
                                    byte[] v6 = new byte[16];
                                    Marshal.Copy(dataPtr, v6, 0, 16);
                                    ip = new IPAddress(v6).ToString();
                                }
                                if (!string.IsNullOrEmpty(ip) && !DomainClassifier.IsLocalAddress(ip))
                                {
                                    _ipToDomain[ip] = dom;
                                    RetroEnrichIp(ip, dom);
                                }
                                rCur = hdr.pNext;
                            }
                        }
                        finally { DnsRecordListFree(pRes, 1); }
                    }
                }
            }
            catch { }
        }

        private void RetroEnrichIp(string ip, string domain)
        {
            lock (_recordLock)
            {
                foreach (var r in _records.Values)
                {
                    if (r.RemoteIp == ip && string.IsNullOrEmpty(r.Domain))
                    {
                        r.Domain = domain;
                        r.Category = DomainClassifier.Classify(domain, ip, r.ProcessName);
                        r.CategoryLabel = CategoryMeta.GetLabel(r.Category);
                    }
                }
            }
        }

        private void PollTcpIPv4()
        {
            int bufSize = 0;
            GetExtendedTcpTable(IntPtr.Zero, ref bufSize, false, AF_INET, TCP_TABLE_OWNER_PID_ALL, 0);
            if (bufSize <= 0) return;
            IntPtr ptr = Marshal.AllocHGlobal(bufSize);
            try
            {
                if (GetExtendedTcpTable(ptr, ref bufSize, false, AF_INET, TCP_TABLE_OWNER_PID_ALL, 0) != 0) return;
                int count = Marshal.ReadInt32(ptr);
                IntPtr rowPtr = IntPtr.Add(ptr, 4);
                int rowSize = Marshal.SizeOf(typeof(MIB_TCPROW_OWNER_PID));

                for (int i = 0; i < count; i++)
                {
                    var row = (MIB_TCPROW_OWNER_PID)Marshal.PtrToStructure(rowPtr, typeof(MIB_TCPROW_OWNER_PID));
                    rowPtr = IntPtr.Add(rowPtr, rowSize);

                    // Skip LISTEN (2) and empty remote 0.0.0.0
                    if (row.state == 2 || row.remoteAddr == 0) continue;

                    string remoteIp = new IPAddress(row.remoteAddr).ToString();
                    int remotePort = (int)(((row.remotePort & 0xFF) << 8) | ((row.remotePort & 0xFF00) >> 8));
                    string dom = ResolveCachedDomain(remoteIp);

                    long deltaOut = 0, deltaIn = 0;
                    if (IsAdmin && !EtwActive)
                    {
                        TryReadTcpEStats(row, out deltaOut, out deltaIn);
                    }
                    UpsertRecord(row.owningPid, dom, remoteIp, remotePort, "TCP", deltaOut, deltaIn, "TCP", false);
                }
            }
            finally { Marshal.FreeHGlobal(ptr); }
        }

        private void TryReadTcpEStats(MIB_TCPROW_OWNER_PID row, out long deltaOut, out long deltaIn)
        {
            deltaOut = 0; deltaIn = 0;
            try
            {
                var baseRow = new MIB_TCPROW
                {
                    state = row.state,
                    localAddr = row.localAddr,
                    localPort = row.localPort,
                    remoteAddr = row.remoteAddr,
                    remotePort = row.remotePort
                };
                string sk = row.localAddr + ":" + row.localPort + "-" + row.remoteAddr + ":" + row.remotePort;
                var rod = new TCP_ESTATS_DATA_ROD_v0();
                uint rc = GetPerTcpConnectionEStats(ref baseRow, 1, IntPtr.Zero, 0, 0, IntPtr.Zero, 0, 0, ref rod, 0, (uint)Marshal.SizeOf(typeof(TCP_ESTATS_DATA_ROD_v0)));
                if (rc != 0)
                {
                    var rw = new TCP_ESTATS_DATA_RW_v0 { EnableCollection = 1 };
                    SetPerTcpConnectionEStats(ref baseRow, 1, ref rw, 0, (uint)Marshal.SizeOf(typeof(TCP_ESTATS_DATA_RW_v0)), 0);
                    return;
                }
                Tuple<ulong, ulong> prev;
                if (_estatsBaseline.TryGetValue(sk, out prev))
                {
                    if (rod.DataBytesOut > prev.Item1) deltaOut = (long)(rod.DataBytesOut - prev.Item1);
                    if (rod.DataBytesIn > prev.Item2) deltaIn = (long)(rod.DataBytesIn - prev.Item2);
                }
                _estatsBaseline[sk] = Tuple.Create(rod.DataBytesOut, rod.DataBytesIn);
            }
            catch { }
        }

        private void PollTcpIPv6()
        {
            int bufSize = 0;
            GetExtendedTcpTable(IntPtr.Zero, ref bufSize, false, AF_INET6, TCP_TABLE_OWNER_PID_ALL, 0);
            if (bufSize <= 0) return;
            IntPtr ptr = Marshal.AllocHGlobal(bufSize);
            try
            {
                if (GetExtendedTcpTable(ptr, ref bufSize, false, AF_INET6, TCP_TABLE_OWNER_PID_ALL, 0) != 0) return;
                int count = Marshal.ReadInt32(ptr);
                IntPtr rowPtr = IntPtr.Add(ptr, 4);
                int rowSize = Marshal.SizeOf(typeof(MIB_TCP6ROW_OWNER_PID));

                for (int i = 0; i < count; i++)
                {
                    var row = (MIB_TCP6ROW_OWNER_PID)Marshal.PtrToStructure(rowPtr, typeof(MIB_TCP6ROW_OWNER_PID));
                    rowPtr = IntPtr.Add(rowPtr, rowSize);
                    if (row.state == 2) continue;

                    var ip = new IPAddress(row.remoteAddr);
                    string remoteIp = ip.ToString();
                    if (remoteIp == "::" || remoteIp == "::1") continue;
                    int remotePort = (int)(((row.remotePort & 0xFF) << 8) | ((row.remotePort & 0xFF00) >> 8));
                    string dom = ResolveCachedDomain(remoteIp);
                    UpsertRecord(row.owningPid, dom, remoteIp, remotePort, "TCP6", 0, 0, "TCP6", false);
                }
            }
            finally { Marshal.FreeHGlobal(ptr); }
        }

        private void PollUdpIPv4()
        {
            // UDP sockets do not expose remote IP via MIB_UDPROW (ETW handles live UDP destinations),
            // so we only rely on ETW for UDP remote endpoints; nothing noisy here.
        }

        private string ResolveCachedDomain(string ip)
        {
            if (string.IsNullOrEmpty(ip) || DomainClassifier.IsLocalAddress(ip)) return "";
            string dom;
            if (_ipToDomain.TryGetValue(ip, out dom)) return dom;

            if (_rdnsPending.TryAdd(ip, true))
            {
                string ipCopy = ip;
                Task.Run(() =>
                {
                    try
                    {
                        var he = Dns.GetHostEntry(ipCopy);
                        if (he != null && !string.IsNullOrEmpty(he.HostName) && he.HostName != ipCopy)
                        {
                            string clean = he.HostName.ToLowerInvariant().TrimEnd('.');
                            _ipToDomain[ipCopy] = clean;
                            // Retroactively enrich existing records with this IP!
                            lock (_recordLock)
                            {
                                foreach (var r in _records.Values)
                                {
                                    if (r.RemoteIp == ipCopy && string.IsNullOrEmpty(r.Domain))
                                    {
                                        r.Domain = clean;
                                        r.Category = DomainClassifier.Classify(clean, ipCopy, r.ProcessName);
                                        r.CategoryLabel = CategoryMeta.GetLabel(r.Category);
                                    }
                                }
                            }
                        }
                    }
                    catch { }
                });
            }
            return "";
        }

        private Tuple<string, string> ResolveProcess(int pid)
        {
            if (pid == 0) return Tuple.Create("System Idle", "");
            if (pid == 4) return Tuple.Create("System (Kernel)", @"C:\Windows\System32\ntoskrnl.exe");
            Tuple<string, string> cached;
            if (_pidCache.TryGetValue(pid, out cached)) return cached;

            string name = "PID " + pid;
            string path = "";
            try
            {
                using (var proc = Process.GetProcessById(pid))
                {
                    name = proc.ProcessName + ".exe";
                    try { path = proc.MainModule != null ? proc.MainModule.FileName : ""; } catch { }
                }
            }
            catch { }

            var tup = Tuple.Create(name, path);
            _pidCache[pid] = tup;
            return tup;
        }

        private void UpsertRecord(int pid, string domain, string remoteIp, int remotePort, string proto, long bytesSent, long bytesRecv, string source, bool blockedByHosts)
        {
            // Never record MASK NetAnalyzer's own PID!
            if (pid == _selfPid) return;
            // Ignore self-loopback noise unless blocked telemetry domain
            if (!blockedByHosts && string.IsNullOrEmpty(domain) && DomainClassifier.IsLocalAddress(remoteIp))
                return;

            var pInfo = ResolveProcess(pid);
            string procName = pInfo.Item1;
            string procPath = pInfo.Item2;

            // Normalize grouping key: Process + (Domain or IP) + Port
            string targetId = !string.IsNullOrEmpty(domain) ? domain : remoteIp;
            if (string.IsNullOrEmpty(targetId)) return;

            // If we have a domain from DNS and later a TCP connection to its IP, keep domain unified!
            if (!string.IsNullOrEmpty(domain) && _hostsBlockedDomains.Contains(domain))
                blockedByHosts = true;

            string key = procName + "|" + targetId + "|" + (proto == "DNS" ? "DNS" : remotePort.ToString());
            string nowStr = DateTime.Now.ToString("HH:mm:ss");

            lock (_recordLock)
            {
                ConnectionRecord rec;
                if (!_records.TryGetValue(key, out rec))
                {
                    var cat = DomainClassifier.Classify(domain, remoteIp, procName);
                    rec = new ConnectionRecord
                    {
                        Key = key,
                        ProcessName = procName,
                        ProcessPath = procPath,
                        Pid = pid,
                        Domain = domain ?? "",
                        RemoteIp = remoteIp ?? "",
                        RemotePort = remotePort,
                        Protocol = proto,
                        Category = cat,
                        CategoryLabel = CategoryMeta.GetLabel(cat),
                        BlockedByHosts = blockedByHosts,
                        BytesSent = bytesSent,
                        BytesReceived = bytesRecv,
                        HitCount = 1,
                        FirstSeen = nowStr,
                        LastSeen = nowStr,
                        Source = source
                    };
                    _records[key] = rec;
                }
                else
                {
                    rec.HitCount++;
                    rec.LastSeen = nowStr;
                    rec.BytesSent += bytesSent;
                    rec.BytesReceived += bytesRecv;
                    if (!string.IsNullOrEmpty(domain) && string.IsNullOrEmpty(rec.Domain))
                    {
                        rec.Domain = domain;
                        rec.Category = DomainClassifier.Classify(domain, rec.RemoteIp, rec.ProcessName);
                        rec.CategoryLabel = CategoryMeta.GetLabel(rec.Category);
                    }
                    if (!string.IsNullOrEmpty(remoteIp) && string.IsNullOrEmpty(rec.RemoteIp))
                        rec.RemoteIp = remoteIp;
                    if (blockedByHosts) rec.BlockedByHosts = true;
                }
            }
        }

        public List<ConnectionRecord> GetRecordsSnapshot()
        {
            lock (_recordLock)
            {
                return _records.Values.Select(r => new ConnectionRecord
                {
                    Key = r.Key,
                    ProcessName = r.ProcessName,
                    ProcessPath = r.ProcessPath,
                    Pid = r.Pid,
                    Domain = r.Domain,
                    RemoteIp = r.RemoteIp,
                    RemotePort = r.RemotePort,
                    Protocol = r.Protocol,
                    Category = r.Category,
                    CategoryLabel = r.CategoryLabel,
                    BlockedByHosts = r.BlockedByHosts,
                    BytesSent = r.BytesSent,
                    BytesReceived = r.BytesReceived,
                    HitCount = r.HitCount,
                    FirstSeen = r.FirstSeen,
                    LastSeen = r.LastSeen,
                    Source = r.Source
                }).OrderBy(r => CategoryMeta.GetSeverityOrder(r.Category))
                  .ThenByDescending(r => r.BytesSent + r.BytesReceived)
                  .ThenByDescending(r => r.HitCount)
                  .ToList();
            }
        }

        public CaptureReport BuildReport(string customProfileLabel = null)
        {
            var snap = GetSystemSnapshot();
            var recs = GetRecordsSnapshot();

            long nicEndSent, nicEndRecv;
            GetTotalNicBytes(out nicEndSent, out nicEndRecv);

            var external = recs.Where(r => r.Category != TrafficCategory.LocalOrNtp).ToList();
            var uniqueDoms = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in external)
            {
                string id = !string.IsNullOrEmpty(r.Domain) ? r.Domain : r.RemoteIp;
                if (!string.IsNullOrEmpty(id)) uniqueDoms.Add(id);
            }

            // Build per-process summaries
            var procGroups = external.GroupBy(r => r.ProcessName, StringComparer.OrdinalIgnoreCase).Select(g =>
            {
                var dests = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                int telCnt = 0;
                long sent = 0, recv = 0;
                int hits = 0;
                TrafficCategory worstCat = TrafficCategory.ThirdPartyApp;
                int worstOrder = 99;
                string path = "";
                foreach (var r in g)
                {
                    dests.Add(!string.IsNullOrEmpty(r.Domain) ? r.Domain : r.RemoteIp);
                    if (r.Category == TrafficCategory.TelemetryMS || r.Category == TrafficCategory.CloudAdsBingMS) telCnt++;
                    sent += r.BytesSent;
                    recv += r.BytesReceived;
                    hits += r.HitCount;
                    int ord = CategoryMeta.GetSeverityOrder(r.Category);
                    if (ord < worstOrder) { worstOrder = ord; worstCat = r.Category; }
                    if (string.IsNullOrEmpty(path) && !string.IsNullOrEmpty(r.ProcessPath)) path = r.ProcessPath;
                }
                return new ProcessSummary
                {
                    ProcessName = g.Key,
                    ProcessPath = path,
                    UniqueDestinations = dests.Count,
                    TelemetryDestinations = telCnt,
                    BytesSent = sent,
                    BytesReceived = recv,
                    TotalHits = hits,
                    DominantCategory = worstCat,
                    TopCategory = CategoryMeta.GetLabel(worstCat)
                };
            }).OrderByDescending(p => p.TelemetryDestinations)
              .ThenByDescending(p => p.UniqueDestinations)
              .ToList();

            var report = new CaptureReport
            {
                ProfileLabel = !string.IsNullOrWhiteSpace(customProfileLabel)
                    ? customProfileLabel
                    : (snap.IsMask11 ? "MASK 11 (by Sirch)" : "Windows 11 Classique"),
                IsMask11 = snap.IsMask11,
                OsProductName = snap.OsProductName,
                OsDisplayVersion = snap.OsDisplayVersion,
                OsBuild = snap.OsBuild,
                MachineName = Environment.MachineName,
                CaptureWasAdminEtw = EtwActive || IsAdmin,
                CaptureStartUtc = CaptureStartUtc == DateTime.MinValue ? DateTime.UtcNow.ToString("o") : CaptureStartUtc.ToString("o"),
                CaptureEndUtc = DateTime.UtcNow.ToString("o"),
                DurationSeconds = CaptureStartUtc == DateTime.MinValue ? 0 : Math.Max(1, (int)(DateTime.UtcNow - CaptureStartUtc).TotalSeconds),
                TotalRamGb = snap.TotalRamGb,
                UsedRamGb = snap.UsedRamGb,
                UsedRamPercent = snap.UsedRamPercent,
                RunningProcessCount = snap.RunningProcessCount,
                RunningServiceCount = snap.RunningServiceCount,
                HostsBlockedTelemetryEntries = snap.HostsBlockedCount,
                TotalExternalEndpoints = external.Count,
                UniqueExternalDomains = uniqueDoms.Count,
                TelemetryOnlyCount = external.Count(r => r.Category == TrafficCategory.TelemetryMS && !r.BlockedByHosts),
                CloudAdsOnlyCount = external.Count(r => r.Category == TrafficCategory.CloudAdsBingMS && !r.BlockedByHosts),
                TelemetryAndAdsCount = external.Count(r => (r.Category == TrafficCategory.TelemetryMS || r.Category == TrafficCategory.CloudAdsBingMS) && !r.BlockedByHosts),
                SmartScreenCount = external.Count(r => r.Category == TrafficCategory.SmartScreenSecurity),
                WindowsUpdateStoreCount = external.Count(r => r.Category == TrafficCategory.WindowsUpdateStore),
                ActiveTalkingProcesses = procGroups.Count,
                BlockedByHostsCount = external.Count(r => r.BlockedByHosts),
                TotalBytesSent = external.Sum(r => r.BytesSent),
                TotalBytesReceived = external.Sum(r => r.BytesReceived),
                NicDeltaBytesSent = Math.Max(0, nicEndSent - _nicStartSent),
                NicDeltaBytesReceived = Math.Max(0, nicEndRecv - _nicStartRecv),
                Connections = recs,
                Processes = procGroups
            };

            return report;
        }

        public void Dispose()
        {
            StopCapture();
        }
    }
}
