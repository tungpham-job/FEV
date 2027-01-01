using System;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Windows.Media;

namespace FevFastCopy
{
    // コピー元の1項目 (ファイルまたはフォルダ)
    public class SourceItem : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        public string FullPath { get; private set; }
        public string Name { get; private set; }
        public string Parent { get; private set; }
        public bool IsFolder { get; private set; }
        public int Files { get; private set; }
        public long Bytes { get; private set; }
        public string SizeText { get; private set; }
        public Geometry Icon { get; set; }

        // フォルダの集計中は true
        public bool IsCounting { get; private set; }
        public readonly CancellationTokenSource Removed = new CancellationTokenSource();

        // 存在しないパス、ドライブ直下は null と理由を返す
        public static SourceItem Create(string path, out string error)
        {
            error = null;
            try
            {
                string full = Path.GetFullPath(path);
                if (full.Length > 3) full = full.TrimEnd('\\');
                bool folder = Directory.Exists(full);
                if (!folder && !File.Exists(full))
                {
                    error = "Không tìm thấy: " + path;
                    return null;
                }
                string name = Path.GetFileName(full);
                if (name.Length == 0)
                {
                    error = "Không chọn được cả ổ đĩa hoặc thư mục gốc chia sẻ: " + path;
                    return null;
                }
                SourceItem item = new SourceItem();
                item.FullPath = full;
                item.Name = name;
                item.Parent = Path.GetDirectoryName(full) ?? "";
                if (item.Parent.Length == 0) item.Parent = full.Substring(0, full.Length - name.Length);
                item.IsFolder = folder;
                item.IsCounting = folder;
                item.Files = folder ? 0 : 1;
                item.Bytes = folder ? 0 : new FileInfo(full).Length;
                item.SizeText = folder ? "Đang đếm..." : FormatSize(item.Bytes);
                return item;
            }
            catch (Exception ex)
            {
                error = path + ": " + Fmt.Error(ex);
                return null;
            }
        }

        // 保存した内容からの復元 (ファイルの有無は確認しない)
        public static SourceItem Restore(string full, bool folder)
        {
            return new SourceItem { FullPath = full, Name = Path.GetFileName(full), Parent = Path.GetDirectoryName(full) ?? "", IsFolder = folder };
        }

        public void SetFolderTotal(int files, long bytes, bool incomplete)
        {
            IsCounting = false;
            Files = files;
            Bytes = bytes;
            SizeText = Fmt.Count(files) + " file · " + FormatSize(bytes) + (incomplete ? " (chưa đọc hết)" : "");
            if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs("SizeText"));
        }

        public static string FormatSize(long bytes)
        {
            return Fmt.Size(bytes);
        }
    }
}
