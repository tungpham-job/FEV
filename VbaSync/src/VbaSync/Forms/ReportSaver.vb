Imports System.IO
Imports System.Text
Imports System.Windows.Forms
Imports VbaSync.Core

Namespace Forms

    ''' <summary>Hộp thoại Lưu báo cáo HTML (mặc định Desktop, tên Compare_tênfile_yyyyMMdd_HHmmss.html).</summary>
    Friend NotInheritable Class ReportSaver
        Private Sub New()
        End Sub

        ''' <summary>Trả về đường dẫn đã lưu, hoặc Nothing nếu hủy hoặc lỗi (lỗi đã báo).</summary>
        Public Shared Function Save(owner As IWin32Window, baseName As String, html As String) As String
            Dim safe As String = baseName
            For Each c As Char In Path.GetInvalidFileNameChars()
                safe = safe.Replace(c, "_"c)
            Next
            Using dlg As New SaveFileDialog()
                dlg.Title = Loc.T("Xuất báo cáo HTML")
                dlg.Filter = "HTML (*.html)|*.html"
                dlg.DefaultExt = "html"
                dlg.AddExtension = True
                dlg.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
                dlg.FileName = "Compare_" & safe & "_" & DateTime.Now.ToString("yyyyMMdd_HHmmss") & ".html"
                dlg.OverwritePrompt = True
                If dlg.ShowDialog(owner) <> DialogResult.OK Then Return Nothing
                Try
                    File.WriteAllText(dlg.FileName, html, New UTF8Encoding(True))
                    AppData.Log("Xuất báo cáo HTML: " & dlg.FileName)
                    Return dlg.FileName
                Catch ex As Exception
                    AppData.Log("Không ghi được báo cáo HTML " & dlg.FileName & ": " & ex.Message)
                    MessageDialog.Show(owner, ex.Message, "Không lưu được báo cáo", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                    Return Nothing
                End Try
            End Using
        End Function
    End Class

End Namespace
