using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace ViralForge
{
    /// <summary>Навантаження комп’ютера (з ViralCut2): процесор, пам’ять, відеокарта, вільне місце.</summary>
    static class SystemStats
    {
        [StructLayout(LayoutKind.Sequential)]
        struct FILETIME { public uint Low, High; public ulong Value { get { return ((ulong)High << 32) | Low; } } }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        class MEMORYSTATUSEX
        {
            public uint dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            public uint dwMemoryLoad;
            public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user);
        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)] static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX m);

        static ulong lastIdle, lastTotal;
        static PerformanceCounter[] gpuCounters;
        static DateTime gpuListAt;
        static bool gpuBroken;

        public class Snapshot { public int Cpu = -1, Ram = -1, Gpu = -1; public double RamUsedGb, RamTotalGb, DiskFreeGb = -1; }

        public static Snapshot Read(string folder)
        {
            var s = new Snapshot();
            try
            {
                FILETIME idle, kernel, user;
                if (GetSystemTimes(out idle, out kernel, out user))
                {
                    ulong total = kernel.Value + user.Value;   // kernel уже містить idle
                    if (lastTotal > 0 && total > lastTotal)
                        s.Cpu = (int)Math.Round(100.0 * (1 - (double)(idle.Value - lastIdle) / (total - lastTotal)));
                    lastIdle = idle.Value; lastTotal = total;
                }
            }
            catch { }
            try
            {
                var m = new MEMORYSTATUSEX();
                if (GlobalMemoryStatusEx(m))
                {
                    s.Ram = (int)m.dwMemoryLoad;
                    s.RamTotalGb = m.ullTotalPhys / 1073741824.0;
                    s.RamUsedGb = (m.ullTotalPhys - m.ullAvailPhys) / 1073741824.0;
                }
            }
            catch { }
            s.Gpu = ReadGpu();
            try
            {
                var root = Path.GetPathRoot(Path.GetFullPath(string.IsNullOrEmpty(folder) ? AppSettings.LocalDir : folder));
                var d = new DriveInfo(root);
                if (d.IsReady) s.DiskFreeGb = d.AvailableFreeSpace / 1073741824.0;
            }
            catch { }
            return s;
        }

        /// <summary>Завантаженість відеокарти — лічильники Windows «GPU Engine» (3D і кодування відео).</summary>
        static int ReadGpu()
        {
            if (gpuBroken) return -1;
            try
            {
                if (gpuCounters == null || DateTime.UtcNow - gpuListAt > TimeSpan.FromSeconds(30))
                {
                    if (gpuCounters != null) foreach (var c in gpuCounters) c.Dispose();
                    if (!PerformanceCounterCategory.Exists("GPU Engine")) { gpuBroken = true; return -1; }
                    var cat = new PerformanceCounterCategory("GPU Engine");
                    gpuCounters = cat.GetInstanceNames()
                        .Where(n => n.EndsWith("engtype_3D") || n.EndsWith("engtype_VideoEncode") || n.EndsWith("engtype_VideoDecode"))
                        .Select(n => new PerformanceCounter("GPU Engine", "Utilization Percentage", n, true)).ToArray();
                    foreach (var c in gpuCounters) { try { c.NextValue(); } catch { } }
                    gpuListAt = DateTime.UtcNow;
                    return -1;
                }
                // за типом рушія беремо найзавантаженіший процес, а з типів — максимум
                double best = 0;
                var byType = new System.Collections.Generic.Dictionary<string, double>();
                foreach (var c in gpuCounters)
                {
                    double v;
                    try { v = c.NextValue(); } catch { continue; }
                    var type = c.InstanceName.Substring(c.InstanceName.LastIndexOf("engtype_", StringComparison.Ordinal));
                    double cur;
                    byType.TryGetValue(type, out cur);
                    byType[type] = cur + v;
                }
                foreach (var v in byType.Values) best = Math.Max(best, v);
                return (int)Math.Min(100, Math.Round(best));
            }
            catch { gpuBroken = true; return -1; }
        }

        public static string Format(Snapshot s)
        {
            var parts = new System.Collections.Generic.List<string>();
            if (s.Cpu >= 0) parts.Add("Процесор " + s.Cpu + "%");
            if (s.Ram >= 0) parts.Add("Пам’ять " + s.RamUsedGb.ToString("0.0") + " з " + s.RamTotalGb.ToString("0") + " ГБ");
            if (s.Gpu >= 0) parts.Add("Відеокарта " + s.Gpu + "%");
            if (s.DiskFreeGb >= 0) parts.Add("Вільно на диску " + (s.DiskFreeGb >= 100 ? s.DiskFreeGb.ToString("0") : s.DiskFreeGb.ToString("0.0")) + " ГБ");
            return string.Join("  ·  ", parts);
        }
    }
}
