Imports System.Collections
Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.Globalization
Imports System.IO
Imports System.Net
Imports System.Reflection
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Web.Script.Serialization

Namespace Core

    ''' <summary>Thông tin một bản phát hành trên GitHub Releases.</summary>
    Public NotInheritable Class UpdateInfo
        Public Property Tag As String
        Public Property Version As Version
        Public Property DownloadUrl As String
        Public Property Size As Long
        ''' <summary>SHA-256 dạng hex thường (64 ký tự), lấy từ digest của asset hoặc từ file VbaSync.exe.sha256.</summary>
        Public Property Sha256 As String
        Public Property Notes As String
    End Class

    ''' <summary>
    ''' Tự cập nhật từ GitHub Releases: tìm bản mới, tải VbaSync.exe về cạnh exe đang chạy, kiểm tra toàn vẹn
    ''' (kích thước, SHA-256, đầu file MZ, số phiên bản trong file khớp tag), đổi tên exe cũ thành .bak rồi đặt bản mới vào.
    ''' Quy ước release: tag "vbasync-vX.Y.Z", asset "VbaSync.exe" (và tùy chọn "VbaSync.exe.sha256").
    ''' Mọi hàm chạy được trên luồng nền; không đụng giao diện.
    ''' </summary>
    Public NotInheritable Class UpdateService
        Private Sub New()
        End Sub

        Public Const Repo As String = "tungpham-job/FEV"
        Public Const TagPrefix As String = "vbasync-v"
        Public Const AssetName As String = "VbaSync.exe"
        Public Const ShaAssetName As String = "VbaSync.exe.sha256"
        Private Const OfficialApi As String = "https://api.github.com/repos/" & Repo & "/releases?per_page=30"
        ''' <summary>Bản cũ chỉ chờ ngắn để phát hiện bản mới chết ngay lúc khởi động; bản mới tự chờ bản cũ thoát rồi mới hiện form nên hai cửa sổ không cùng hiện.</summary>
        Private Const StartWaitMs As Integer = 1500
        ''' <summary>Bản mới chờ bản cũ thoát tối đa bao lâu trước khi tự trả bản cũ về chỗ cũ.</summary>
        Public Const OldExitWaitMs As Integer = 20000

        ''' <summary>Chỉ để kiểm thử: biến môi trường VBASYNC_UPDATE_API, chỉ nhận địa chỉ cục bộ http://127.0.0.1:...</summary>
        Private Shared Function ApiUrl() As String
            Dim o As String = Environment.GetEnvironmentVariable("VBASYNC_UPDATE_API")
            If Not String.IsNullOrEmpty(o) AndAlso o.StartsWith("http://127.0.0.1", StringComparison.Ordinal) Then Return o
            Return OfficialApi
        End Function

        Private Shared Function IsAllowedUrl(url As String) As Boolean
            Dim u As Uri = Nothing
            If Not Uri.TryCreate(url, UriKind.Absolute, u) Then Return False
            If u.Scheme = Uri.UriSchemeHttp Then Return u.Host = "127.0.0.1" AndAlso ApiUrl() <> OfficialApi
            If u.Scheme <> Uri.UriSchemeHttps Then Return False
            Dim h As String = u.Host.ToLowerInvariant()
            Return h = "github.com" OrElse h.EndsWith(".github.com", StringComparison.Ordinal) OrElse h.EndsWith(".githubusercontent.com", StringComparison.Ordinal)
        End Function

        Private Shared Function NewRequest(url As String, accept As String) As HttpWebRequest
            If Not IsAllowedUrl(url) Then Throw New InvalidOperationException("Địa chỉ không được phép: " & url)
            ServicePointManager.SecurityProtocol = ServicePointManager.SecurityProtocol Or SecurityProtocolType.Tls12
            Dim r As HttpWebRequest = CType(WebRequest.Create(url), HttpWebRequest)
            r.UserAgent = "VbaSync-Updater"
            r.Accept = accept
            r.Timeout = 20000
            r.ReadWriteTimeout = 20000
            Return r
        End Function

        ''' <summary>Phiên bản đang chạy (3 số).</summary>
        Public Shared Function CurrentVersion() As Version
            Dim v As Version = Assembly.GetExecutingAssembly().GetName().Version
            Return Norm(v)
        End Function

        Private Shared Function Norm(v As Version) As Version
            Return New Version(Math.Max(v.Major, 0), Math.Max(v.Minor, 0), Math.Max(v.Build, 0))
        End Function

        ''' <summary>Tag "vbasync-v1.19.6" thành Version 1.19.6; tag không đúng quy ước trả về Nothing.</summary>
        Public Shared Function ParseTag(tag As String) As Version
            If tag Is Nothing OrElse Not tag.StartsWith(TagPrefix, StringComparison.OrdinalIgnoreCase) Then Return Nothing
            Dim m As Match = Regex.Match(tag.Substring(TagPrefix.Length), "^(\d+)\.(\d+)(?:\.(\d+))?$")
            If Not m.Success Then Return Nothing
            ' Số quá lớn (tràn Integer) thì coi như tag không hợp lệ, không làm hỏng cả bước kiểm tra cập nhật
            Dim major, minor, build As Integer
            If Not Integer.TryParse(m.Groups(1).Value, NumberStyles.None, CultureInfo.InvariantCulture, major) Then Return Nothing
            If Not Integer.TryParse(m.Groups(2).Value, NumberStyles.None, CultureInfo.InvariantCulture, minor) Then Return Nothing
            If m.Groups(3).Success AndAlso Not Integer.TryParse(m.Groups(3).Value, NumberStyles.None, CultureInfo.InvariantCulture, build) Then Return Nothing
            Return New Version(major, minor, build)
        End Function

        Private Shared Function ReadAll(url As String, accept As String) As String
            Using resp As WebResponse = NewRequest(url, accept).GetResponse()
                Using sr As New StreamReader(resp.GetResponseStream(), Encoding.UTF8)
                    Return sr.ReadToEnd()
                End Using
            End Using
        End Function

        Private Shared Function Str(d As IDictionary, key As String) As String
            If d.Contains(key) AndAlso d(key) IsNot Nothing Then Return Convert.ToString(d(key), CultureInfo.InvariantCulture)
            Return ""
        End Function

        ''' <summary>
        ''' Bản phát hành mới nhất (không draft, không prerelease, đúng quy ước tag, có asset VbaSync.exe và có SHA-256).
        ''' Nothing nếu chưa có bản nào hợp lệ. Ném lỗi khi không kết nối được hoặc dữ liệu hỏng.
        ''' </summary>
        Public Shared Function FetchLatest() As UpdateInfo
            Dim json As String = ReadAll(ApiUrl(), "application/vnd.github+json")
            Return PickLatest(json)
        End Function

        ''' <summary>Tách riêng để kiểm thử với JSON giả.</summary>
        Public Shared Function PickLatest(json As String) As UpdateInfo
            Dim ser As New JavaScriptSerializer() With {.MaxJsonLength = 8 * 1024 * 1024}
            Dim list As IEnumerable = TryCast(ser.DeserializeObject(json), IEnumerable)
            If list Is Nothing Then Throw New InvalidDataException("Dữ liệu release không đúng định dạng")
            Dim best As UpdateInfo = Nothing
            For Each o As Object In list
                Dim rel As IDictionary = TryCast(o, IDictionary)
                If rel Is Nothing Then Continue For
                If Str(rel, "draft") = "True" OrElse Str(rel, "prerelease") = "True" Then Continue For
                Dim ver As Version = ParseTag(Str(rel, "tag_name"))
                If ver Is Nothing Then Continue For
                If best IsNot Nothing AndAlso ver <= best.Version Then Continue For
                Dim info As UpdateInfo = ReadAssets(rel, ver)
                If info IsNot Nothing Then best = info
            Next
            Return best
        End Function

        Private Shared Function ReadAssets(rel As IDictionary, ver As Version) As UpdateInfo
            Dim assets As IEnumerable = TryCast(If(rel.Contains("assets"), rel("assets"), Nothing), IEnumerable)
            If assets Is Nothing Then Return Nothing
            Dim info As New UpdateInfo() With {.Tag = Str(rel, "tag_name"), .Version = ver, .Notes = Str(rel, "body")}
            Dim shaUrl As String = Nothing
            For Each a As Object In assets
                Dim d As IDictionary = TryCast(a, IDictionary)
                If d Is Nothing Then Continue For
                Dim name As String = Str(d, "name")
                If String.Equals(name, AssetName, StringComparison.OrdinalIgnoreCase) Then
                    info.DownloadUrl = Str(d, "browser_download_url")
                    Long.TryParse(Str(d, "size"), NumberStyles.Integer, CultureInfo.InvariantCulture, info.Size)
                    Dim dg As String = Str(d, "digest")
                    If dg.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) Then info.Sha256 = dg.Substring(7).ToLowerInvariant()
                ElseIf String.Equals(name, ShaAssetName, StringComparison.OrdinalIgnoreCase) Then
                    shaUrl = Str(d, "browser_download_url")
                End If
            Next
            If String.IsNullOrEmpty(info.DownloadUrl) Then Return Nothing
            If Not IsHex64(info.Sha256) AndAlso Not String.IsNullOrEmpty(shaUrl) Then
                Dim m As Match = Regex.Match(ReadAll(shaUrl, "application/octet-stream"), "\b[0-9a-fA-F]{64}\b")
                If m.Success Then info.Sha256 = m.Value.ToLowerInvariant()
            End If
            ' Không có SHA-256 thì không cập nhật (không thể kiểm tra toàn vẹn)
            If Not IsHex64(info.Sha256) Then Return Nothing
            Return info
        End Function

        Private Shared Function IsHex64(s As String) As Boolean
            Return Not String.IsNullOrEmpty(s) AndAlso Regex.IsMatch(s, "^[0-9a-f]{64}$")
        End Function

        Public Shared Function IsNewer(info As UpdateInfo) As Boolean
            Return info IsNot Nothing AndAlso info.Version > CurrentVersion()
        End Function

        ''' <summary>Tải về destPath (ghi đè), báo tiến độ 0..100. Ném lỗi nếu không khớp kích thước, SHA-256, đầu file MZ hoặc số phiên bản.</summary>
        Public Shared Sub DownloadAndVerify(info As UpdateInfo, destPath As String, progress As Action(Of Integer))
            Try
                Dim sha As SHA256 = SHA256.Create()
                Dim total As Long = 0
                Using resp As WebResponse = NewRequest(info.DownloadUrl, "application/octet-stream").GetResponse()
                    Dim len As Long = resp.ContentLength
                    Using src As Stream = resp.GetResponseStream()
                        Using dst As New FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None)
                            Dim buf(81919) As Byte
                            Dim n As Integer = src.Read(buf, 0, buf.Length)
                            While n > 0
                                dst.Write(buf, 0, n)
                                sha.TransformBlock(buf, 0, n, Nothing, 0)
                                total += n
                                If progress IsNot Nothing AndAlso len > 0 Then progress(CInt(Math.Min(100L, total * 100L \ len)))
                                n = src.Read(buf, 0, buf.Length)
                            End While
                            sha.TransformFinalBlock(buf, 0, 0)
                        End Using
                    End Using
                End Using
                Verify(info, destPath, total, BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant())
            Catch
                Try
                    If File.Exists(destPath) Then File.Delete(destPath)
                Catch
                End Try
                Throw
            End Try
        End Sub

        Private Shared Sub Verify(info As UpdateInfo, path As String, total As Long, hash As String)
            If info.Size > 0 AndAlso total <> info.Size Then Throw New InvalidDataException("File tải về sai kích thước (" & total & " / " & info.Size & " byte)")
            If hash <> info.Sha256 Then Throw New InvalidDataException("File tải về không khớp SHA-256")
            Dim head(1) As Byte
            Using fs As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)
                If fs.Read(head, 0, 2) < 2 OrElse head(0) <> &H4D OrElse head(1) <> &H5A Then Throw New InvalidDataException("File tải về không phải file chương trình (.exe)")
            End Using
            Dim fv As FileVersionInfo = FileVersionInfo.GetVersionInfo(path)
            Dim got As Version = Nothing
            If Not Version.TryParse(fv.FileVersion, got) OrElse Norm(got) <> info.Version Then
                Throw New InvalidDataException("Số phiên bản trong file (" & fv.FileVersion & ") không khớp bản phát hành " & info.Tag)
            End If
        End Sub

        ''' <summary>Kiểm tra thư mục chứa exe có ghi được không (tạo rồi xóa một file thử).</summary>
        Public Shared Function CanWriteDir(dir As String) As Boolean
            Try
                Dim p As String = Path.Combine(dir, ".vbasync_write_test_" & Guid.NewGuid().ToString("N"))
                File.WriteAllText(p, "x")
                File.Delete(p)
                Return True
            Catch
                Return False
            End Try
        End Function

        ''' <summary>
        ''' Đặt bản mới thay exe: exe cũ (đang chạy vẫn đổi tên được) thành "VbaSync.exe.bak", bản mới vào chỗ cũ, khởi động nó.
        ''' Nếu đổi tên lỗi hoặc bản mới thoát trong <see cref="StartWaitMs"/> ms thì trả exe cũ về chỗ cũ (rollback).
        ''' True = bản mới đang chạy, bên gọi nên thoát; False = đã rollback (lý do trong <paramref name="err"/>).
        ''' </summary>
        Public Shared Function Install(exePath As String, newPath As String, ByRef err As String) As Boolean
            Dim bak As String = exePath & ".bak"
            Dim swapped As Boolean = False
            Try
                If File.Exists(bak) Then File.Delete(bak)
                Try
                    If File.Exists(exePath & ".failed") Then File.Delete(exePath & ".failed")
                Catch
                End Try
                File.Move(exePath, bak)
                Try
                    File.Move(newPath, exePath)
                    swapped = True
                Catch
                    File.Move(bak, exePath)
                    Throw
                End Try
                Dim psi As New ProcessStartInfo(exePath, "--updated " & Process.GetCurrentProcess().Id) With {.UseShellExecute = False, .WorkingDirectory = Path.GetDirectoryName(exePath)}
                Using p As Process = Process.Start(psi)
                    If p.WaitForExit(StartWaitMs) Then Throw New InvalidOperationException("Bản mới thoát ngay sau khi khởi động (mã " & p.ExitCode & ")")
                End Using
                Return True
            Catch ex As Exception
                err = ex.Message
                If swapped Then
                    Try
                        File.Delete(exePath)
                        File.Move(bak, exePath)
                    Catch ex2 As Exception
                        err &= " | Rollback lỗi: " & ex2.Message & " (bản cũ còn ở " & bak & ")"
                    End Try
                End If
                Try
                    If File.Exists(newPath) Then File.Delete(newPath)
                Catch
                End Try
                Return False
            End Try
        End Function


        ''' <summary>Số tiến trình bản cũ sau tham số --updated (0 nếu không có).</summary>
        Public Shared Function UpdatedFromPid(args As String()) As Integer
            If args Is Nothing Then Return 0
            For i As Integer = 0 To args.Length - 1
                If args(i) = "--updated" Then
                    Dim pid As Integer = 0
                    If i + 1 < args.Length AndAlso Integer.TryParse(args(i + 1), pid) AndAlso pid > 0 Then Return pid
                    Return 0
                End If
            Next
            Return 0
        End Function

        ''' <summary>Bản mới chờ bản cũ (pid) thoát hẳn. True = đã thoát hoặc không còn tiến trình đó.</summary>
        Public Shared Function WaitForOldExit(pid As Integer, timeoutMs As Integer) As Boolean
            Try
                Using p As Process = Process.GetProcessById(pid)
                    Return p.WaitForExit(timeoutMs)
                End Using
            Catch ex As ArgumentException
                Return True
            Catch
                Return False
            End Try
        End Function

        ''' <summary>
        ''' Bản mới gọi khi bản cũ không chịu thoát: đổi tên chính nó (đang chạy vẫn đổi tên được) thành .failed rồi đặt .bak về chỗ exe.
        ''' True = đã trả bản cũ về chỗ cũ.
        ''' </summary>
        Public Shared Function RestoreOld(exePath As String, ByRef err As String) As Boolean
            Dim bak As String = exePath & ".bak"
            Try
                If Not File.Exists(bak) Then
                    err = "Không thấy " & bak
                    Return False
                End If
                File.Move(exePath, exePath & ".failed")
                File.Move(bak, exePath)
                Return True
            Catch ex As Exception
                err = ex.Message
                Return False
            End Try
        End Function
    End Class

End Namespace
