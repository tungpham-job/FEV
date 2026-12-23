Imports System.Drawing
Imports System.IO
Imports System.Text
Imports System.Web.Script.Serialization

Namespace Core

    Public Enum TokenKind
        Normal = 0
        Keyword = 1
        Comment = 2
        StringLit = 3
        Number = 4
        Directive = 5
    End Enum

    Public Class TokenStyle
        Public Property Fore As String = "#000000"
        ''' <summary>Rỗng nghĩa là theo nền khung code.</summary>
        Public Property Back As String = ""
        Public Property Bold As Boolean
        Public Property Italic As Boolean

        Public Function Clone() As TokenStyle
            Return New TokenStyle With {.Fore = Fore, .Back = Back, .Bold = Bold, .Italic = Italic}
        End Function
    End Class

    ''' <summary>Cài đặt của người dùng, lưu ở %APPDATA%\VbaSync\settings.json.</summary>
    Public Class AppSettings
        Public Const BackgroundKey As String = "Background"
        Public Shared ReadOnly Keys As String() = {"Normal", "Keyword", "Comment", "String", "Number", "Directive", BackgroundKey}

        ''' <summary>"Light" hoặc "Dark".</summary>
        Public Const DefaultTheme As String = "Light"
        ''' <summary>Ngôn ngữ mặc định: dùng chung cho lần chạy đầu trên máy mới, Khôi phục mặc định và giá trị không hợp lệ trong settings.json.</summary>
        Public Const DefaultLanguage As String = "ja"
        Public Property Theme As String = DefaultTheme
        ''' <summary>"vi" hoặc "ja".</summary>
        Public Property Language As String = DefaultLanguage
        Public Property BackupKeep As Integer = 10
        ''' <summary>Import mà compile báo lỗi: True = hỏi và mặc định hủy (chưa ghi vào file VBA); False = ghi file rồi mới báo như bản cũ (v1.59.0).</summary>
        Public Property ImportCancelOnCompileError As Boolean = True
        ''' <summary>Số mục tối đa của mỗi danh sách Gần đây (1–50).</summary>
        Public Property RecentKeep As Integer = 10
        ''' <summary>Số ngày giữ dòng log trong vbasync.log (1–365); dòng cũ hơn bị xóa khi mở tool.</summary>
        Public Property LogKeepDays As Integer = 30
        ''' <summary>Số dòng giống nhau giữ quanh mỗi đoạn khác biệt khi bật Ẩn dòng giống nhau (0–20); áp cho cửa sổ so sánh và báo cáo HTML.</summary>
        Public Property ContextLines As Integer = 3
        ''' <summary>Tab Compare: nhấp đúp mục có Preview thì mở thẳng Preview, không qua cửa sổ Compare (mặc định bật).</summary>
        Public Property SkipCompareWhenPreview As Boolean = True
        Public Property FontName As String = "Consolas"
        Public Property FontSize As Double = 10.0
        ''' <summary>Cửa sổ Compare: các ô Bỏ qua (nhớ lần chọn gần nhất).</summary>
        Public Property IgnoreSpace As Boolean
        Public Property IgnoreCase As Boolean
        Public Property IgnoreBlank As Boolean
        ''' <summary>Tab Compare: Tùy chọn so sánh (đối tượng so sánh và các mục Bỏ qua), chọn trước khi bấm So sánh.</summary>
        Public Property CmpCode As Boolean = True
        Public Property CmpLayout As Boolean
        Public Property CmpValues As Boolean
        Public Property CmpFormat As Boolean
        Public Property CmpObjects As Boolean
        Public Property CmpDocMain As Boolean
        Public Property CmpDocAux As Boolean
        Public Property CmpDocComment As Boolean
        Public Property CmpDocFormat As Boolean
        Public Property CmpDocObjects As Boolean
        Public Property CmpIgnoreSpace As Boolean
        Public Property CmpIgnoreCase As Boolean
        Public Property CmpIgnoreBlank As Boolean
        Public Property CmpIgnoreComment As Boolean
        Public Property CmpIgnoreRowPos As Boolean
        Public Property CmpRowKey As String = "A"
        Public Property CmpDwg As DwgOptions = New DwgOptions()
        ''' <summary>Các file đang chọn trên thẻ ở lần dùng trước (tab Sync: file VBA + thư mục code; tab Compare: File A và B).</summary>
        Public Property SyncSaved As Boolean
        Public Property SyncFile As String = ""
        Public Property SyncDir As String = ""
        Public Property CompareFileA As String = ""
        Public Property CompareFileB As String = ""
        ''' <summary>Chế độ đang mở khi đóng app: True = Compare mode, False = Sync mode (mặc định). Mở lại app vào đúng chế độ này.</summary>
        Public Property StartCompare As Boolean
        ''' <summary>Vị trí và kích thước cửa sổ lần dùng trước, dạng "x,y,w,h" (rỗng = chưa nhớ).</summary>
        Public Property MainBounds As String = ""
        Public Property MainMaximized As Boolean
        Public Property CompareBounds As String = ""
        Public Property CompareMaximized As Boolean
        ''' <summary>Vị trí và kích thước cửa sổ Preview (Excel, Word, UserForm dùng chung một giá trị), dạng "x,y,w,h" (rỗng = chưa nhớ).</summary>
        Public Property PreviewBounds As String = ""
        Public Property PreviewMaximized As Boolean
        ''' <summary>Màu code khi tone Sáng.</summary>
        Public Property Styles As New Dictionary(Of String, TokenStyle)
        ''' <summary>Màu code khi tone Tối.</summary>
        Public Property DarkStyles As New Dictionary(Of String, TokenStyle)

        Private Shared _current As AppSettings

        Private Shared ReadOnly Property FilePath As String
            Get
                Return Path.Combine(AppData.Dir, "settings.json")
            End Get
        End Property

        Public Shared Property Current As AppSettings
            Get
                If _current Is Nothing Then _current = Load()
                Return _current
            End Get
            Set(value As AppSettings)
                _current = value
            End Set
        End Property

        Public ReadOnly Property IsDark As Boolean
            Get
                Return Theme = "Dark"
            End Get
        End Property

        ''' <summary>Bộ màu code đang dùng theo tone.</summary>
        <ScriptIgnore>
        Public ReadOnly Property ActiveStyles As Dictionary(Of String, TokenStyle)
            Get
                Return If(IsDark, DarkStyles, Styles)
            End Get
        End Property

        <ScriptIgnore>
        Public ReadOnly Property PresetName As String
            Get
                Return If(IsDark, VsCodeDark, VsCodeLight)
            End Get
        End Property

        Public Shared Function KeyOf(kind As TokenKind) As String
            Select Case kind
                Case TokenKind.Keyword : Return "Keyword"
                Case TokenKind.Comment : Return "Comment"
                Case TokenKind.StringLit : Return "String"
                Case TokenKind.Number : Return "Number"
                Case TokenKind.Directive : Return "Directive"
                Case Else : Return "Normal"
            End Select
        End Function

        ''' <summary>Màu mặc định: tone Sáng giống VBA Editor (chuỗi, số, chỉ thị VBA Editor không có màu riêng nên chọn thêm), tone Tối giống VS Code Dark.</summary>
        Public Shared Function DefaultStyle(key As String, dark As Boolean) As TokenStyle
            If dark Then
                Select Case key
                    Case "Keyword" : Return New TokenStyle With {.Fore = "#569CD6"}
                    Case "Comment" : Return New TokenStyle With {.Fore = "#6A9955"}
                    Case "String" : Return New TokenStyle With {.Fore = "#CE9178"}
                    Case "Number" : Return New TokenStyle With {.Fore = "#B5CEA8"}
                    Case "Directive" : Return New TokenStyle With {.Fore = "#C586C0"}
                    Case BackgroundKey : Return New TokenStyle With {.Fore = "#D4D4D4", .Back = "#1E1E1E"}
                    Case Else : Return New TokenStyle With {.Fore = "#D4D4D4"}
                End Select
            End If
            Select Case key
                Case "Keyword" : Return New TokenStyle With {.Fore = "#0000FF"}
                Case "Comment" : Return New TokenStyle With {.Fore = "#008000"}
                Case "String" : Return New TokenStyle With {.Fore = "#A31515"}
                Case "Number" : Return New TokenStyle With {.Fore = "#098658"}
                Case "Directive" : Return New TokenStyle With {.Fore = "#AF00DB"}
                Case BackgroundKey : Return New TokenStyle With {.Fore = "#000000", .Back = "#FFFFFF"}
                Case Else : Return New TokenStyle With {.Fore = "#000000"}
            End Select
        End Function

        Public Function DefaultStyle(key As String) As TokenStyle
            Return DefaultStyle(key, IsDark)
        End Function

        Public Const VsCodeLight As String = "VS Code Light"
        Public Const VsCodeDark As String = "VS Code Dark"

        ''' <summary>Tên các bộ màu có sẵn của tone, theo thứ tự hiện trong danh sách. Bộ đầu tiên (VS Code) là mặc định khi Đặt lại.</summary>
        Public Shared Function PresetNames(dark As Boolean) As String()
            Return If(dark, New String() {VsCodeDark, "GitHub Dark", "Night Owl", "Ayu Mirage"},
                      New String() {VsCodeLight, "GitHub Light", "Xcode Light", "Solarized Light"})
        End Function

        ''' <summary>Màu của các bộ có sẵn (trừ VS Code, lấy từ DefaultStyle): chữ, nền, từ khóa, chú thích, chuỗi, số, chỉ thị.</summary>
        Private Shared Function PresetColors(name As String) As String()
            Select Case name
                Case "GitHub Light" : Return New String() {"#24292F", "#FFFFFF", "#CF222E", "#6E7781", "#0A3069", "#0550AE", "#8250DF"}
                Case "Solarized Light" : Return New String() {"#657B83", "#FDF6E3", "#859900", "#93A1A1", "#2AA198", "#D33682", "#CB4B16"}
                Case "Xcode Light" : Return New String() {"#000000", "#FFFFFF", "#AD3DA4", "#5D6C79", "#D12F1B", "#272AD8", "#78492A"}
                Case "GitHub Dark" : Return New String() {"#C9D1D9", "#0D1117", "#FF7B72", "#8B949E", "#A5D6FF", "#79C0FF", "#D2A8FF"}
                Case "Night Owl" : Return New String() {"#D6DEEB", "#011627", "#C792EA", "#637777", "#ECC48D", "#F78C6C", "#7FDBCA"}
                Case "Ayu Mirage" : Return New String() {"#CCCAC2", "#1F2430", "#FFAD66", "#707A8C", "#D5FF80", "#DFBFFF", "#73D0FF"}
                Case Else : Return Nothing
            End Select
        End Function

        ''' <summary>Màu một thành phần của bộ màu có sẵn; VS Code (và tên không biết) trả về màu mặc định của tone.</summary>
        Public Shared Function PresetStyle(name As String, key As String, dark As Boolean) As TokenStyle
            Dim c As String() = PresetColors(name)
            If c Is Nothing Then Return DefaultStyle(key, dark)
            Select Case key
                Case "Keyword" : Return New TokenStyle With {.Fore = c(2)}
                Case "Comment" : Return New TokenStyle With {.Fore = c(3)}
                Case "String" : Return New TokenStyle With {.Fore = c(4)}
                Case "Number" : Return New TokenStyle With {.Fore = c(5)}
                Case "Directive" : Return New TokenStyle With {.Fore = c(6)}
                Case BackgroundKey : Return New TokenStyle With {.Fore = c(0), .Back = c(1)}
                Case Else : Return New TokenStyle With {.Fore = c(0)}
            End Select
        End Function

        ''' <summary>Áp một bộ màu có sẵn lên tone đang chọn.</summary>
        Public Sub ApplyPreset(name As String)
            Dim d As New Dictionary(Of String, TokenStyle)
            For Each k As String In Keys
                d(k) = PresetStyle(name, k, IsDark)
            Next
            If IsDark Then DarkStyles = d Else Styles = d
        End Sub

        ''' <summary>Áp một bộ màu của tôi (đã nhập) lên tone đang chọn; withFont thì áp cả font và cỡ chữ trong file.</summary>
        Public Sub ApplyThemeFile(t As ThemeFile, withFont As Boolean)
            Dim d As New Dictionary(Of String, TokenStyle)
            For Each k As String In Keys
                d(k) = t.Styles(k).Clone()
            Next
            If IsDark Then DarkStyles = d Else Styles = d
            If withFont Then
                If Not String.IsNullOrWhiteSpace(t.Font) Then FontName = t.Font
                If t.FontSize > 0 Then FontSize = Math.Max(7.0, Math.Min(24.0, t.FontSize))
            End If
        End Sub

        ''' <summary>Tên bộ màu (có sẵn hoặc của tôi) mà màu hiện tại đang khớp hoàn toàn; Nothing nếu đã chỉnh riêng.</summary>
        Public Function CurrentPresetName() As String
            For Each name As String In PresetNames(IsDark)
                If MatchesStyles(Function(k) PresetStyle(name, k, IsDark)) Then Return name
            Next
            For Each name As String In ThemeLibrary.Names(IsDark)
                Dim t As ThemeFile = ThemeLibrary.Find(name, IsDark)
                If t IsNot Nothing AndAlso MatchesStyles(Function(k) t.Styles(k)) Then Return name
            Next
            Return Nothing
        End Function

        Private Function MatchesStyles(getStyle As Func(Of String, TokenStyle)) As Boolean
            For Each k As String In Keys
                Dim a As TokenStyle = ActiveStyles(k), b As TokenStyle = getStyle(k)
                If Not String.Equals(a.Fore, b.Fore, StringComparison.OrdinalIgnoreCase) OrElse
                   Not String.Equals(If(a.Back, ""), If(b.Back, ""), StringComparison.OrdinalIgnoreCase) OrElse
                   a.Bold <> b.Bold OrElse a.Italic <> b.Italic Then Return False
            Next
            Return True
        End Function

        Public Shared Function ParseColor(hex As String, fallback As Color) As Color
            Try
                If Not String.IsNullOrWhiteSpace(hex) Then Return ColorTranslator.FromHtml(hex.Trim())
            Catch
            End Try
            Return fallback
        End Function

        Public Shared Function ToHex(c As Color) As String
            Return "#" & c.R.ToString("X2") & c.G.ToString("X2") & c.B.ToString("X2")
        End Function

        ''' <summary>Đưa bộ màu code của tone đang chọn về mặc định.</summary>
        Public Sub ResetStyles()
            Dim d As New Dictionary(Of String, TokenStyle)
            For Each k As String In Keys
                d(k) = DefaultStyle(k, IsDark)
            Next
            If IsDark Then DarkStyles = d Else Styles = d
        End Sub

        Public Sub ResetAll()
            Theme = DefaultTheme
            Language = DefaultLanguage
            BackupKeep = 10
            RecentKeep = 10
            LogKeepDays = 30
            ContextLines = 3
            SkipCompareWhenPreview = True
            FontName = "Consolas"
            FontSize = 10.0
            Styles = New Dictionary(Of String, TokenStyle)
            DarkStyles = New Dictionary(Of String, TokenStyle)
            ' Kích thước và vị trí các cửa sổ về mặc định (cửa sổ đang mở được đặt lại ở SettingsForm sau khi Lưu)
            MainBounds = "" : MainMaximized = False
            CompareBounds = "" : CompareMaximized = False
            PreviewBounds = "" : PreviewMaximized = False
            Normalize()
        End Sub

        ''' <summary>Bổ sung mục thiếu và đưa giá trị về khoảng hợp lệ.</summary>
        Private Sub Normalize()
            If Styles Is Nothing Then Styles = New Dictionary(Of String, TokenStyle)
            If DarkStyles Is Nothing Then DarkStyles = New Dictionary(Of String, TokenStyle)
            For Each k As String In Keys
                If Not Styles.ContainsKey(k) OrElse Styles(k) Is Nothing Then Styles(k) = DefaultStyle(k, False)
                If Not DarkStyles.ContainsKey(k) OrElse DarkStyles(k) Is Nothing Then DarkStyles(k) = DefaultStyle(k, True)
            Next
            If Theme <> "Dark" Then Theme = DefaultTheme
            If Language <> "ja" AndAlso Language <> "vi" Then Language = DefaultLanguage
            BackupKeep = Math.Max(1, Math.Min(50, BackupKeep))
            RecentKeep = Math.Max(1, Math.Min(50, RecentKeep))
            LogKeepDays = Math.Max(1, Math.Min(365, LogKeepDays))
            ContextLines = Math.Max(0, Math.Min(20, ContextLines))
            FontSize = Math.Max(7.0, Math.Min(24.0, FontSize))
            If String.IsNullOrWhiteSpace(FontName) Then FontName = "Consolas"
        End Sub

        Public Function IsDefaultStyles() As Boolean
            For Each k As String In Keys
                Dim a As TokenStyle = ActiveStyles(k), b As TokenStyle = DefaultStyle(k)
                If Not String.Equals(a.Fore, b.Fore, StringComparison.OrdinalIgnoreCase) OrElse
                   Not String.Equals(a.Back, b.Back, StringComparison.OrdinalIgnoreCase) OrElse
                   a.Bold <> b.Bold OrElse a.Italic <> b.Italic Then Return False
            Next
            Return True
        End Function
        Public Function Clone() As AppSettings
            Dim js As New JavaScriptSerializer()
            Dim c As AppSettings = js.Deserialize(Of AppSettings)(js.Serialize(Me))
            c.Normalize()
            Return c
        End Function

        Public Shared Function Load() As AppSettings
            Dim s As AppSettings = Nothing
            Try
                If File.Exists(FilePath) Then
                    Dim text As String = File.ReadAllText(FilePath, Encoding.UTF8)
                    Try
                        s = New JavaScriptSerializer().Deserialize(Of AppSettings)(text)
                    Catch ex As Exception
                        ' Một trường sai kiểu không được làm mất cả cài đặt: đọc từng trường, trường nào lỗi thì bỏ
                        AppData.Log("settings.json has an invalid field, reading field by field: " & ex.Message)
                        s = LoadTolerant(text)
                    End Try
                End If
            Catch ex As Exception
                AppData.Log("Could not read settings.json: " & ex.Message)
                AtomicFile.KeepCorrupt(FilePath)
            End Try
            If s Is Nothing Then s = New AppSettings()
            s.Normalize()
            Return s
        End Function

        Private Shared Function LoadTolerant(text As String) As AppSettings
            Dim ser As New JavaScriptSerializer()
            Dim d As Dictionary(Of String, Object) = TryCast(ser.DeserializeObject(text), Dictionary(Of String, Object))
            If d Is Nothing Then Throw New InvalidDataException("settings.json không phải đối tượng JSON")
            Dim s As New AppSettings()
            For Each p As System.Reflection.PropertyInfo In GetType(AppSettings).GetProperties()
                Dim v As Object = Nothing
                If Not p.CanWrite OrElse p.GetIndexParameters().Length > 0 OrElse Not d.TryGetValue(p.Name, v) Then Continue For
                Try
                    p.SetValue(s, ser.ConvertToType(v, p.PropertyType), Nothing)
                Catch ex As Exception
                    AppData.Log("settings.json: ignored invalid field " & p.Name & ": " & ex.Message)
                End Try
            Next
            Return s
        End Function

        Public Sub Save()
            Try
                AtomicFile.WriteAllText(FilePath, New JavaScriptSerializer().Serialize(Me), New UTF8Encoding(False))
            Catch ex As Exception
                AppData.Log("Could not write settings.json: " & ex.Message)
            End Try
        End Sub
    End Class

End Namespace
