using System;
using System.Collections.Generic;

namespace FevFastCopy
{
    // コピー速度と残り時間の推定 (直近の進み具合を使う)
    public class Estimator
    {
        private const double Span = 10;            // 直近何秒を見るか
        private const double MinSeconds = 3;       // これより短い間は推定しない
        // 1ファイルの手間を容量に換算する値。小さいファイルが多いと容量だけでは短く見積もるため
        private const double PerFile = 1048576;

        private struct Sample
        {
            public double Seconds;
            public long Bytes;
            public int Files;
        }

        private readonly Sample origin;
        private readonly List<Sample> samples = new List<Sample>();

        // bytes / files は今回の実行前に完了していた分
        public Estimator(long bytes, int files)
        {
            origin = new Sample { Bytes = bytes, Files = files };
            samples.Add(origin);
        }

        public void Add(double seconds, long bytes, int files)
        {
            samples.Add(new Sample { Seconds = seconds, Bytes = bytes, Files = files });
            while (samples.Count > 1 && samples[1].Seconds <= seconds - Span) samples.RemoveAt(0);
        }

        // 直近に進みがない (大きいファイルのコピー中) 場合は開始からの平均
        private Sample From
        {
            get
            {
                Sample first = samples[0], last = samples[samples.Count - 1];
                return first.Bytes == last.Bytes && first.Files == last.Files ? origin : first;
            }
        }

        public double BytesPerSecond
        {
            get
            {
                Sample from = From, last = samples[samples.Count - 1];
                double time = last.Seconds - from.Seconds;
                return time > 0 ? (last.Bytes - from.Bytes) / time : 0;
            }
        }

        // 進み具合 (0～1)。残り時間と同じく、ファイル数の手間も含める
        public static double Ratio(long doneBytes, int doneFiles, long totalBytes, int totalFiles)
        {
            double total = totalBytes + totalFiles * PerFile;
            return total > 0 ? (doneBytes + doneFiles * PerFile) / total : 1;
        }

        // 推定できない間は null
        public double? SecondsLeft(long totalBytes, int totalFiles)
        {
            Sample from = From, last = samples[samples.Count - 1];
            double time = last.Seconds - from.Seconds;
            double done = (last.Bytes - from.Bytes) + (last.Files - from.Files) * PerFile;
            if (last.Seconds < MinSeconds || time <= 0 || done <= 0) return null;
            double rest = (totalBytes - last.Bytes) + (totalFiles - last.Files) * PerFile;
            return Math.Max(0, rest) / (done / time);
        }
    }
}
