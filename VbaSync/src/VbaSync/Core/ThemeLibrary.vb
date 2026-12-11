Imports System.IO
Imports System.Text
Imports System.Web.Script.Serialization

Namespace Core

    ''' <summary>Nội dung một file bộ màu code (xuất/nhập ở tab Giao diện code): tên, tone, font và màu từng thành phần.</summary>
    Public Class ThemeFile
        Public Property Format As String = ThemeLibrary.FormatName
        Public Property Version As Integer = 1
        Public Property Name As String = ""
        ''' <summary>"Light" hoặc "Dark".</summary>
        Public Property Tone As String = "Dark"
        Public Property Font As String = ""
        Public Property FontSize As Double
        Public Property Styles As New Dictionary(Of String, TokenStyle)

        <ScriptIgnore>
        Public ReadOnly Property IsDark As Boolean
            Get
                Return Tone = "Dark"
            End Get
        End Property
    End Class

    ''' <summary>Thư viện "Bộ màu của tôi": mỗi bộ màu đã nhập là một file .json trong %APPDATA%\VbaSync\themes\.</summary>
    Public NotInheritable Class ThemeLibrary
        Private Sub New()
        End Sub

        Public Const FormatName As String = "VbaSyncTheme"

        Public Shared ReadOnly Property Dir As String
            Get
                Dim d As String = Path.Combine(AppData.Dir, "themes")
                Directory.CreateDirectory(d)
                Return d
            End Get
        End Property

        ''' <summary>Đọc và kiểm tra nội dung file. Trả về Nothing và đặt err (một dòng, không dấu chấm cuối) nếu không hợp lệ.</summary>
        Public Shared Function Parse(json As String, ByRef err As String) As ThemeFile
            err = Nothing
            Dim t As ThemeFile
            Try
                t = New JavaScriptSerializer().Deserialize(Of ThemeFile)(json)
            Catch
                err = "File không phải bộ màu của VbaSync"
                Return Nothing
            End Try
            If t Is Nothing OrElse t.Format <> FormatName OrElse t.Styles Is Nothing Then
                err = "File không phải bộ màu của VbaSync"
                Return Nothing
            End If
            If t.Tone <> "Light" AndAlso t.Tone <> "Dark" Then
                err = "Tone trong file phải là Light hoặc Dark"
                Return Nothing
            End If
            If String.IsNullOrWhiteSpace(t.Name) Then
                err = "Bộ màu chưa có tên"
                Return Nothing
            End If
            For Each k As String In AppSettings.Keys
                If Not t.Styles.ContainsKey(k) OrElse t.Styles(k) Is Nothing Then
                    err = "Thiếu thành phần " & k
                    Return Nothing
                End If
                Dim st As TokenStyle = t.Styles(k)
                If Not IsColor(st.Fore) OrElse (Not String.IsNullOrEmpty(st.Back) AndAlso Not IsColor(st.Back)) Then
                    err = "Mã màu không hợp lệ ở " & k
                    Return Nothing
                End If
            Next
            t.Name = t.Name.Trim()
            Return t
        End Function

        Private Shared Function IsColor(hex As String) As Boolean
            If String.IsNullOrWhiteSpace(hex) Then Return False
            Return System.Text.RegularExpressions.Regex.IsMatch(hex.Trim(), "^#[0-9A-Fa-f]{6}$")
        End Function

        ''' <summary>Tên các bộ màu của tôi theo tone, theo thứ tự tên. File hỏng bị bỏ qua.</summary>
        Public Shared Function Names(dark As Boolean) As List(Of String)
            Dim list As New List(Of String)
            For Each p As String In SafeFiles()
                Dim t As ThemeFile = ReadFile(p)
                If t IsNot Nothing AndAlso t.IsDark = dark Then list.Add(t.Name)
            Next
            list.Sort(StringComparer.CurrentCultureIgnoreCase)
            Return list
        End Function

        Public Shared Function Find(name As String, dark As Boolean) As ThemeFile
            For Each p As String In SafeFiles()
                Dim t As ThemeFile = ReadFile(p)
                If t IsNot Nothing AndAlso t.IsDark = dark AndAlso String.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase) Then Return t
            Next
            Return Nothing
        End Function

        Private Shared Function SafeFiles() As String()
            Try
                Return Directory.GetFiles(Dir, "*.json")
            Catch
                Return New String() {}
            End Try
        End Function

        Private Shared Function ReadFile(path As String) As ThemeFile
            Try
                Dim err As String = Nothing
                Return Parse(File.ReadAllText(path, Encoding.UTF8), err)
            Catch
                Return Nothing
            End Try
        End Function

        ''' <summary>Nhập file ngoài vào thư viện (copy sang thư mục themes). Trùng tên với bộ có sẵn hoặc bộ đã nhập thì thêm " (2)", " (3)"...</summary>
        Public Shared Function Import(path As String, ByRef err As String) As ThemeFile
            Dim t As ThemeFile
            Try
                t = Parse(File.ReadAllText(path, Encoding.UTF8), err)
            Catch ex As Exception
                err = "Không đọc được file: " & ex.Message
                Return Nothing
            End Try
            If t Is Nothing Then Return Nothing

            Dim dark As Boolean = t.IsDark
            Dim taken As New HashSet(Of String)(AppSettings.PresetNames(dark), StringComparer.OrdinalIgnoreCase)
            For Each n As String In Names(dark)
                taken.Add(n)
            Next
            Dim baseName As String = t.Name
            Dim n2 As Integer = 1
            Do While taken.Contains(t.Name)
                n2 += 1
                t.Name = baseName & " (" & n2 & ")"
            Loop

            Try
                File.WriteAllText(UniquePath(t.Name, t.Tone), New JavaScriptSerializer().Serialize(t), New UTF8Encoding(False))
            Catch ex As Exception
                err = "Không lưu được bộ màu: " & ex.Message
                Return Nothing
            End Try
            Return t
        End Function

        Private Shared Function UniquePath(name As String, tone As String) As String
            Dim safe As String = name
            For Each c As Char In Path.GetInvalidFileNameChars()
                safe = safe.Replace(c, "_"c)
            Next
            Dim p As String = Path.Combine(Dir, safe & "_" & tone & ".json")
            Dim i As Integer = 1
            Do While File.Exists(p)
                i += 1
                p = Path.Combine(Dir, safe & "_" & tone & "_" & i & ".json")
            Loop
            Return p
        End Function

        ''' <summary>Ghi bộ màu đang dùng của tone hiện tại (kèm font, cỡ chữ) ra file; trả về thông báo lỗi hoặc Nothing.</summary>
        Public Shared Function Export(path As String, name As String, s As AppSettings) As String
            Try
                Dim t As New ThemeFile With {.Name = name, .Tone = If(s.IsDark, "Dark", "Light"), .Font = s.FontName, .FontSize = s.FontSize}
                For Each k As String In AppSettings.Keys
                    t.Styles(k) = s.ActiveStyles(k).Clone()
                Next
                File.WriteAllText(path, FormatJson(t), New UTF8Encoding(True))
                Return Nothing
            Catch ex As Exception
                Return "Không ghi được file: " & ex.Message
            End Try
        End Function

        ''' <summary>JSON dễ đọc: mỗi thành phần một dòng.</summary>
        Private Shared Function FormatJson(t As ThemeFile) As String
            Dim js As New JavaScriptSerializer()
            Dim sb As New StringBuilder()
            sb.AppendLine("{")
            sb.AppendLine("  ""Format"": " & js.Serialize(t.Format) & ", ""Version"": " & t.Version & ",")
            sb.AppendLine("  ""Name"": " & js.Serialize(t.Name) & ", ""Tone"": " & js.Serialize(t.Tone) & ",")
            sb.AppendLine("  ""Font"": " & js.Serialize(t.Font) & ", ""FontSize"": " & t.FontSize.ToString(Globalization.CultureInfo.InvariantCulture) & ",")
            sb.AppendLine("  ""Styles"": {")
            Dim i As Integer = 0
            For Each k As String In AppSettings.Keys
                i += 1
                sb.Append("    " & js.Serialize(k) & ": " & js.Serialize(t.Styles(k)))
                sb.AppendLine(If(i < AppSettings.Keys.Length, ",", ""))
            Next
            sb.AppendLine("  }")
            sb.AppendLine("}")
            Return sb.ToString()
        End Function

        Public Shared Sub Remove(name As String, dark As Boolean)
            For Each p As String In SafeFiles()
                Dim t As ThemeFile = ReadFile(p)
                If t IsNot Nothing AndAlso t.IsDark = dark AndAlso String.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase) Then
                    Try
                        File.Delete(p)
                    Catch ex As Exception
                        AppData.Log("Could not delete theme " & p & ": " & ex.Message)
                    End Try
                End If
            Next
        End Sub
    End Class

End Namespace
