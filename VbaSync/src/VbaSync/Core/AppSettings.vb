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
        Public Property Theme As String = "Light"
        ''' <summary>"vi" hoặc "ja".</summary>
        Public Property Language As String = "vi"
        Public Property BackupKeep As Integer = 10
        ''' <summary>Số mục tối đa của mỗi danh sách Gần đây (1–50).</summary>
        Public Property RecentKeep As Integer = 10
        Public Property FontName As String = "Consolas"
        Public Property FontSize As Double = 10.0
        ''' <summary>Cửa sổ Compare: các ô Bỏ qua (nhớ lần chọn gần nhất).</summary>
        Public Property IgnoreSpace As Boolean
        Public Property IgnoreCase As Boolean
        Public Property IgnoreBlank As Boolean
        ''' <summary>Các file đang chọn trên thẻ ở lần dùng trước (tab Sync: file VBA + thư mục code; tab Compare: File A và B).</summary>
        Public Property SyncSaved As Boolean
        Public Property SyncFile As String = ""
        Public Property SyncDir As String = ""
        Public Property CompareFileA As String = ""
        Public Property CompareFileB As String = ""
        ''' <summary>Vị trí và kích thước cửa sổ lần dùng trước, dạng "x,y,w,h" (rỗng = chưa nhớ).</summary>
        Public Property MainBounds As String = ""
        Public Property MainMaximized As Boolean
        Public Property CompareBounds As String = ""
        Public Property CompareMaximized As Boolean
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
                Return If(IsDark, "Giống VS Code (mặc định)", "Giống VBA Editor (mặc định)")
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

        Public Const GitHubLight As String = "GitHub Light"
        Public Const GitHubDark As String = "GitHub Dark"

        ''' <summary>Tên các bộ màu có sẵn của tone: bộ mặc định trước, rồi các bộ thêm.</summary>
        Public Shared Function PresetNames(dark As Boolean) As String()
            Return If(dark, New String() {"Giống VS Code (mặc định)", GitHubDark}, New String() {"Giống VBA Editor (mặc định)", GitHubLight})
        End Function

        ''' <summary>Màu một thành phần của bộ màu có sẵn; tên không biết thì trả về màu mặc định của tone.</summary>
        Public Shared Function PresetStyle(name As String, key As String, dark As Boolean) As TokenStyle
            If name = GitHubLight Then
                Select Case key
                    Case "Keyword" : Return New TokenStyle With {.Fore = "#CF222E"}
                    Case "Comment" : Return New TokenStyle With {.Fore = "#6E7781"}
                    Case "String" : Return New TokenStyle With {.Fore = "#0A3069"}
                    Case "Number" : Return New TokenStyle With {.Fore = "#0550AE"}
                    Case "Directive" : Return New TokenStyle With {.Fore = "#8250DF"}
                    Case BackgroundKey : Return New TokenStyle With {.Fore = "#24292F", .Back = "#FFFFFF"}
                    Case Else : Return New TokenStyle With {.Fore = "#24292F"}
                End Select
            ElseIf name = GitHubDark Then
                Select Case key
                    Case "Keyword" : Return New TokenStyle With {.Fore = "#FF7B72"}
                    Case "Comment" : Return New TokenStyle With {.Fore = "#8B949E"}
                    Case "String" : Return New TokenStyle With {.Fore = "#A5D6FF"}
                    Case "Number" : Return New TokenStyle With {.Fore = "#79C0FF"}
                    Case "Directive" : Return New TokenStyle With {.Fore = "#D2A8FF"}
                    Case BackgroundKey : Return New TokenStyle With {.Fore = "#C9D1D9", .Back = "#0D1117"}
                    Case Else : Return New TokenStyle With {.Fore = "#C9D1D9"}
                End Select
            End If
            Return DefaultStyle(key, dark)
        End Function

        ''' <summary>Áp một bộ màu có sẵn lên tone đang chọn.</summary>
        Public Sub ApplyPreset(name As String)
            Dim d As New Dictionary(Of String, TokenStyle)
            For Each k As String In Keys
                d(k) = PresetStyle(name, k, IsDark)
            Next
            If IsDark Then DarkStyles = d Else Styles = d
        End Sub

        ''' <summary>Tên bộ màu có sẵn mà màu hiện tại đang khớp hoàn toàn; Nothing nếu đã chỉnh riêng.</summary>
        Public Function CurrentPresetName() As String
            For Each name As String In PresetNames(IsDark)
                If MatchesPreset(name) Then Return name
            Next
            Return Nothing
        End Function

        Private Function MatchesPreset(name As String) As Boolean
            For Each k As String In Keys
                Dim a As TokenStyle = ActiveStyles(k), b As TokenStyle = PresetStyle(name, k, IsDark)
                If Not String.Equals(a.Fore, b.Fore, StringComparison.OrdinalIgnoreCase) OrElse
                   Not String.Equals(a.Back, b.Back, StringComparison.OrdinalIgnoreCase) OrElse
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
            Theme = "Light"
            Language = "vi"
            BackupKeep = 10
            RecentKeep = 10
            FontName = "Consolas"
            FontSize = 10.0
            Styles = New Dictionary(Of String, TokenStyle)
            DarkStyles = New Dictionary(Of String, TokenStyle)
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
            If Theme <> "Dark" Then Theme = "Light"
            If Language <> "ja" Then Language = "vi"
            BackupKeep = Math.Max(1, Math.Min(50, BackupKeep))
            RecentKeep = Math.Max(1, Math.Min(50, RecentKeep))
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
                    s = New JavaScriptSerializer().Deserialize(Of AppSettings)(File.ReadAllText(FilePath, Encoding.UTF8))
                End If
            Catch ex As Exception
                AppData.Log("Không đọc được settings.json: " & ex.Message)
            End Try
            If s Is Nothing Then s = New AppSettings()
            s.Normalize()
            Return s
        End Function

        Public Sub Save()
            Try
                File.WriteAllText(FilePath, New JavaScriptSerializer().Serialize(Me), New UTF8Encoding(False))
            Catch ex As Exception
                AppData.Log("Không ghi được settings.json: " & ex.Message)
            End Try
        End Sub
    End Class

End Namespace
