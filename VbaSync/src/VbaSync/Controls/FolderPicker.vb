Imports System.Runtime.InteropServices
Imports System.Windows.Forms

Namespace Controls

    ''' <summary>
    ''' Hộp thoại chọn thư mục kiểu hiện đại (thanh địa chỉ, ô Folder, nút Select Folder) của Windows Vista trở lên.
    ''' .NET Framework 4.8 không có sẵn nên gọi IFileOpenDialog với FOS_PICKFOLDERS; lỗi COM thì dùng FolderBrowserDialog cũ.
    ''' </summary>
    Public NotInheritable Class FolderPicker
        Private Sub New()
        End Sub

        Private Const FOS_PICKFOLDERS As UInteger = &H20UI
        Private Const FOS_FORCEFILESYSTEM As UInteger = &H40UI
        Private Const FOS_PATHMUSTEXIST As UInteger = &H800UI
        Private Const SIGDN_FILESYSPATH As UInteger = &H80058000UI
        Private Const HR_CANCELLED As Integer = &H800704C7

        <ComImport, Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")>
        Private Class FileOpenDialogCom
        End Class

        <ComImport, Guid("42F85136-DB7E-439C-85F1-E4075D135FC8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
        Private Interface IFileDialog
            <PreserveSig> Function Show(hwndOwner As IntPtr) As Integer
            Sub SetFileTypes(cFileTypes As UInteger, rgFilterSpec As IntPtr)
            Sub SetFileTypeIndex(iFileType As UInteger)
            Sub GetFileTypeIndex(ByRef piFileType As UInteger)
            Sub Advise(pfde As IntPtr, ByRef pdwCookie As UInteger)
            Sub Unadvise(dwCookie As UInteger)
            Sub SetOptions(fos As UInteger)
            Sub GetOptions(ByRef pfos As UInteger)
            Sub SetDefaultFolder(psi As IShellItem)
            Sub SetFolder(psi As IShellItem)
            Sub GetFolder(ByRef ppsi As IShellItem)
            Sub GetCurrentSelection(ByRef ppsi As IShellItem)
            Sub SetFileName(<MarshalAs(UnmanagedType.LPWStr)> pszName As String)
            Sub GetFileName(<MarshalAs(UnmanagedType.LPWStr)> ByRef pszName As String)
            Sub SetTitle(<MarshalAs(UnmanagedType.LPWStr)> pszTitle As String)
            Sub SetOkButtonLabel(<MarshalAs(UnmanagedType.LPWStr)> pszText As String)
            Sub SetFileNameLabel(<MarshalAs(UnmanagedType.LPWStr)> pszLabel As String)
            Sub GetResult(ByRef ppsi As IShellItem)
            Sub AddPlace(psi As IShellItem, fdap As Integer)
            Sub SetDefaultExtension(<MarshalAs(UnmanagedType.LPWStr)> pszDefaultExtension As String)
            Sub Close(hr As Integer)
            Sub SetClientGuid(ByRef guid As Guid)
            Sub ClearClientData()
            Sub SetFilter(pFilter As IntPtr)
        End Interface

        <ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
        Private Interface IShellItem
            Sub BindToHandler(pbc As IntPtr, ByRef bhid As Guid, ByRef riid As Guid, ByRef ppv As IntPtr)
            Sub GetParent(ByRef ppsi As IShellItem)
            Sub GetDisplayName(sigdnName As UInteger, <MarshalAs(UnmanagedType.LPWStr)> ByRef ppszName As String)
            Sub GetAttributes(sfgaoMask As UInteger, ByRef psfgaoAttribs As UInteger)
            Sub Compare(psi As IShellItem, hint As UInteger, ByRef piOrder As Integer)
        End Interface

        <DllImport("shell32.dll", CharSet:=CharSet.Unicode, PreserveSig:=False)>
        Private Shared Function SHCreateItemFromParsingName(<MarshalAs(UnmanagedType.LPWStr)> pszPath As String, pbc As IntPtr,
                                                            ByRef riid As Guid, ByRef ppv As IShellItem) As Integer
        End Function

        ''' <summary>Trả về đường dẫn thư mục đã chọn, Nothing nếu người dùng hủy.</summary>
        Public Shared Function Pick(owner As IWin32Window, title As String, initialDir As String) As String
            Try
                Dim dlg As IFileDialog = DirectCast(New FileOpenDialogCom(), IFileDialog)
                Try
                    Dim opts As UInteger
                    dlg.GetOptions(opts)
                    dlg.SetOptions(opts Or FOS_PICKFOLDERS Or FOS_FORCEFILESYSTEM Or FOS_PATHMUSTEXIST)
                    dlg.SetTitle(title)
                    If Not String.IsNullOrEmpty(initialDir) Then
                        Dim start As String = initialDir
                        Do While start.Length > 0 AndAlso Not IO.Directory.Exists(start)
                            start = IO.Path.GetDirectoryName(start)
                            If start Is Nothing Then start = "" : Exit Do
                        Loop
                        If start.Length > 0 Then
                            Dim iid As Guid = New Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")
                            Dim item As IShellItem = Nothing
                            SHCreateItemFromParsingName(start, IntPtr.Zero, iid, item)
                            If item IsNot Nothing Then dlg.SetFolder(item)
                        End If
                    End If
                    Dim hr As Integer = dlg.Show(If(owner IsNot Nothing, owner.Handle, IntPtr.Zero))
                    If hr = HR_CANCELLED Then Return Nothing
                    If hr <> 0 Then Marshal.ThrowExceptionForHR(hr)
                    Dim res As IShellItem = Nothing
                    dlg.GetResult(res)
                    Dim path As String = Nothing
                    res.GetDisplayName(SIGDN_FILESYSPATH, path)
                    Return path
                Finally
                    Marshal.ReleaseComObject(dlg)
                End Try
            Catch ex As Exception When TypeOf ex Is COMException OrElse TypeOf ex Is InvalidCastException OrElse TypeOf ex Is EntryPointNotFoundException
                Using fb As New FolderBrowserDialog() With {.Description = title, .ShowNewFolderButton = True}
                    If Not String.IsNullOrEmpty(initialDir) AndAlso IO.Directory.Exists(initialDir) Then fb.SelectedPath = initialDir
                    If fb.ShowDialog(owner) <> DialogResult.OK Then Return Nothing
                    Return fb.SelectedPath
                End Using
            End Try
        End Function
    End Class

End Namespace
