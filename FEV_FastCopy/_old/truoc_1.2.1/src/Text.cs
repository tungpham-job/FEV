using System;
using System.Globalization;
using System.IO;

namespace FevFastCopy
{
    // 画面に出す数値とエラーの文言 (ベトナム語表記: 桁区切り「.」、小数点「,」)
    public static class Fmt
    {
        private static readonly NumberFormatInfo Vietnamese = new NumberFormatInfo
        {
            NumberGroupSeparator = ".", NumberDecimalSeparator = ",", NumberGroupSizes = new int[] { 3 }
        };

        public static string Count(long value)
        {
            return value.ToString("#,0", Vietnamese);
        }

        public static string Size(long bytes)
        {
            double mb = bytes / 1048576.0;
            return mb >= 1024 ? (mb / 1024).ToString("#,0.00", Vietnamese) + " GB"
                              : mb.ToString("#,0.0", Vietnamese) + " MB";
        }

        public static string Speed(double bytesPerSecond)
        {
            return bytesPerSecond > 0 ? Size((long)bytesPerSecond) + "/s" : "-";
        }

        public static string Duration(double seconds)
        {
            TimeSpan t = TimeSpan.FromSeconds(Math.Ceiling(seconds));
            return t.TotalMinutes < 1 ? t.Seconds + " giây"
                 : t.TotalHours < 1 ? t.Minutes + " phút " + t.Seconds + " giây"
                 : (int)t.TotalHours + " giờ " + t.Minutes + " phút";
        }

        // Windows のエラー番号を説明文にする。未知の番号は Windows の原文を添える
        public static string Error(int code, string original)
        {
            string text;
            switch (code)
            {
                case 2: case 3: text = "Không tìm thấy file hoặc thư mục."; break;
                case 5: text = "Không có quyền truy cập. Kiểm tra quyền của thư mục."; break;
                case 32: case 33: text = "File đang được chương trình khác mở. Đóng file rồi thử lại."; break;
                case 53: case 67: text = "Không tìm thấy máy chủ hoặc thư mục mạng."; break;
                case 54: case 55: case 59: case 64: case 65: case 121: case 1222: case 1225: case 1231: case 1232: case 1236: text = "Mất kết nối mạng hoặc mạng phản hồi quá chậm."; break;
                case 112: text = "Ổ đích không còn đủ dung lượng."; break;
                case 206: text = "Đường dẫn hoặc tên file quá dài."; break;
                case 1326: text = "Sai tên đăng nhập hoặc mật khẩu mạng."; break;
                default:
                    text = "Lỗi Windows." + (string.IsNullOrEmpty(original) ? "" : " " + original);
                    break;
            }
            return text + " (mã " + code + ")";
        }

        public static string Error(Exception ex)
        {
            AggregateException many = ex as AggregateException;
            if (many != null && many.InnerException != null) ex = many.InnerException;
            if (ex is UnauthorizedAccessException) return Error(5, null);
            if (ex is PathTooLongException) return Error(206, null);
            if (ex is DirectoryNotFoundException || ex is FileNotFoundException) return Error(2, null);
            int result = System.Runtime.InteropServices.Marshal.GetHRForException(ex);
            System.ComponentModel.Win32Exception win32 = ex as System.ComponentModel.Win32Exception;
            if (win32 != null) return Error(win32.NativeErrorCode, win32.Message);
            if ((result & unchecked((int)0xFFFF0000)) == unchecked((int)0x80070000))
                return Error(result & 0xFFFF, ex.Message);
            return "Lỗi không mong đợi: " + ex.Message;
        }
    }
}
