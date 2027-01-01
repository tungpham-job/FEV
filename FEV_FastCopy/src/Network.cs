using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace FevFastCopy
{
    // 接続の確認、遅延の測定、スレッド数の決定、スリープ防止
    internal static class Network
    {
        private const int Samples = 7;
        private const long LargeAverage = 50L * 1024 * 1024;

        // 切断とみなすエラー番号
        public static bool IsNetworkError(int code)
        {
            switch (code)
            {
                case 21: case 53: case 54: case 55: case 59: case 64: case 65: case 67: case 121: case 1222:
                case 1225: case 1231: case 1232: case 1236: case 1256: case 2250: return true;
                default: return false;
            }
        }

        // コピー元とコピー先のドライブ・共有フォルダ (重複なし)
        public static List<string> Roots(IEnumerable<SourceItem> sources, string dest)
        {
            List<string> roots = new List<string> { Path.GetPathRoot(dest) };
            foreach (SourceItem s in sources)
            {
                string root = Path.GetPathRoot(s.FullPath);
                if (!roots.Exists(delegate(string r) { return string.Equals(r, root, StringComparison.OrdinalIgnoreCase); })) roots.Add(root);
            }
            return roots;
        }

        // 切断中は応答まで長く待たされることがあるため、必ず裏で確認する
        public static Task<bool> Probe(List<string> roots)
        {
            return Task.Factory.StartNew(delegate { return roots.TrueForAll(Directory.Exists); },
                                         System.Threading.CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }

        public static bool Reachable(List<string> roots, int milliseconds)
        {
            Task<bool> probe = Probe(roots);
            return probe.Wait(milliseconds) && probe.Result;
        }

        // 最も遅い場所の往復時間 (ミリ秒)
        public static double Latency(List<string> roots)
        {
            Task<double>[] tasks = roots.ConvertAll(delegate(string root)
            {
                return Task.Factory.StartNew(delegate { return Measure(root); }, TaskCreationOptions.LongRunning);
            }).ToArray();
            double worst = 0;
            foreach (Task<double> task in tasks) worst = Math.Max(worst, task.Result);
            return worst;
        }

        // 存在しない毎回違う名前を問い合わせる (Windows の一時記憶で答えが返らないように)
        private static double Measure(string root)
        {
            List<double> times = new List<double>();
            for (int i = 0; i <= Samples; i++)
            {
                Stopwatch watch = Stopwatch.StartNew();
                File.Exists(Path.Combine(root, "~fev" + Guid.NewGuid().ToString("N")));
                if (i > 0) times.Add(watch.Elapsed.TotalMilliseconds);   // 初回は接続の準備を含むので除く
            }
            times.Sort();
            return times[times.Count / 2];
        }

        public static int ChooseThreads(double latency, int files, long bytes)
        {
            if (files > 0 && bytes / files >= LargeAverage) return 4;
            return latency < 5 ? 8 : latency <= 30 ? 16 : 24;
        }

        [DllImport("kernel32.dll")]
        private static extern uint SetThreadExecutionState(uint flags);

        // 呼び出したスレッドが続く間、PC のスリープを防ぐ (画面は消えてよい)
        public static void KeepAwake(bool on)
        {
            SetThreadExecutionState(on ? 0x80000001 : 0x80000000);
        }
    }
}
