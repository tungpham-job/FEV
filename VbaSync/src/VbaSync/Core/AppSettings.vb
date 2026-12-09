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
        Public Property FontName As String = "Consolas"
        Public Property FontSize As Double = 10.0
        Public Property Styles As New Dictionary(Of String, TokenStyle)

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

        ''' <summary>Màu mặc định giống VBA Editor; chuỗi, số, chỉ thị VBA Editor không có màu riêng nên chọn thêm.</summary>
        Public Shared Function DefaultStyle(key As String) As TokenStyle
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

        Public Sub ResetStyles()
            Styles = New Dictionary(Of String, TokenStyle)
            For Each k As String In Keys
                Styles(k) = DefaultStyle(k)
            Next
        End Sub

        Public Sub ResetAll()
            Theme = "Light"
            Language = "vi"
            BackupKeep = 10
            FontName = "Consolas"
            FontSize = 10.0
            ResetStyles()
        End Sub

        ''' <summary>Bổ sung mục thiếu và đưa giá trị về khoảng hợp lệ.</summary>
        Private Sub Normalize()
            If Styles Is Nothing Then Styles = New Dictionary(Of String, TokenStyle)
            For Each k As String In Keys
                If Not Styles.ContainsKey(k) OrElse Styles(k) Is Nothing Then Styles(k) = DefaultStyle(k)
            Next
            If Theme <> "Dark" Then Theme = "Light"
            If Language <> "ja" Then Language = "vi"
            BackupKeep = Math.Max(1, Math.Min(50, BackupKeep))
            FontSize = Math.Max(7.0, Math.Min(24.0, FontSize))
            If String.IsNullOrWhiteSpace(FontName) Then FontName = "Consolas"
        End Sub

        Public Function IsDefaultStyles() As Boolean
            For Each k As String In Keys
                Dim a As TokenStyle = Styles(k), b As TokenStyle = DefaultStyle(k)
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
