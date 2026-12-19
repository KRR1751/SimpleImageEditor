Imports System.IO

Public Class StartForm
    Public Shared MAIN_REG_KEY As String = "Software\Safrely-Production\SimpleImageEditor"
    Public Shared MAIN_PROJECT_PATH As String = ""
    Public Shared PREFERED_EXTENTION As String = ""

    Private projectIcons As ImageList = Nothing
    Private DefaultFolderName As String = "SimpleImageEditor\Projects"

    Private Sub StartForm_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        LoadIcons()

        Dim nofiles As Boolean = False

        Select Case LoadProjects()
            Case 0 ' Unsuccess
                Me.DialogResult = DialogResult.Cancel
                Me.Close()
                Exit Sub
            Case 1 ' Success
                nofiles = False
            Case 2 ' Success but no files
                nofiles = True
        End Select

        If nofiles Then

        End If
    End Sub

    Private Sub StartForm_FormClosing(sender As Object, e As FormClosingEventArgs) Handles Me.FormClosing
        If String.IsNullOrEmpty(MainEditor.CurrentLoadedProjectName) Then
            ' Calling Close() here re-enters FormClosing and overflows the stack.
            Me.DialogResult = DialogResult.Cancel
        End If
    End Sub

    Private Sub ListView1_ItemActivate(sender As Object, e As EventArgs) Handles ListView1.ItemActivate
        Dim lvi As ListViewItem = ListView1.FocusedItem
        'ListView1.HitTest(Cursor.Position).Item

        If lvi IsNot Nothing Then
            MainEditor.CurrentLoadedProjectName = lvi.Tag

            Me.DialogResult = DialogResult.OK
            Me.Close()
        End If
    End Sub

    Public Sub LoadIcons()
        If projectIcons Is Nothing Then
            projectIcons = New ImageList()
            projectIcons.ImageSize = New Size(16, 16)
            projectIcons.TransparentColor = Color.Transparent

            Dim projectIcon As Bitmap = StockIcons.GetIconFromLib("shell32.dll", 3)
            If projectIcon IsNot Nothing Then projectIcons.Images.Add("project", projectIcon)
        End If

        ListView1.SmallImageList = projectIcons
        ListView1.LargeImageList = projectIcons
    End Sub

    ' Sets up a project folder on first run. If our default folder already
    ' exists the user decides whether to pick another one or reuse it.
    Private Function EnsureProjectPath() As Boolean

        DefaultFolderName = My.Computer.Registry.GetValue("HKEY_CURRENT_USER\" & MAIN_REG_KEY, "DefaultProjectPath", "SimpleImageEditor\Projects")
        If Not String.IsNullOrWhiteSpace(MAIN_PROJECT_PATH) AndAlso Directory.Exists(MAIN_PROJECT_PATH) Then Return True

        Dim defaultPath As String = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), DefaultFolderName)

        If Directory.Exists(defaultPath) Then
            ' Zkontroluj, jestli už tam jsou nějaké projekty
            Dim hasProjects As Boolean = False

            PREFERED_EXTENTION = My.Computer.Registry.GetValue("HKEY_CURRENT_USER\" & MAIN_REG_KEY, "PreferedExtention", "sie")
            Dim ext As String = If(String.IsNullOrWhiteSpace(PREFERED_EXTENTION), "sie", PREFERED_EXTENTION.TrimStart("."c).ToLower())

            Try
                For Each dirPath As String In Directory.GetDirectories(defaultPath)
                    For Each filePath As String In Directory.GetFiles(dirPath)
                        Dim fileExt As String = Path.GetExtension(filePath).TrimStart("."c).ToLower()
                        If fileExt = ext Then
                            hasProjects = True
                            Exit For
                        End If
                    Next
                    If hasProjects Then Exit For
                Next
            Catch
                ' Když se nepodaří proskenovat, bereme to jako že žádné projekty nejsou
            End Try

            If hasProjects Then
                ' Už se to používá, prostě to nastav a pokračuj
                MAIN_PROJECT_PATH = defaultPath
            Else
                ' Složka existuje, ale žádný projekt v ní není → zeptej se
                Dim result As DialogResult = MessageBox.Show(
                "A folder that is going to be used for project files already exists. " &
                "Do you want to select a different location?",
                "Project folder", MessageBoxButtons.YesNo, MessageBoxIcon.Question)

                If result = DialogResult.Yes Then
                    ChangeProjectPath(False)
                    Return Not String.IsNullOrWhiteSpace(MAIN_PROJECT_PATH) AndAlso Directory.Exists(MAIN_PROJECT_PATH)
                End If

                MAIN_PROJECT_PATH = defaultPath
            End If
        Else
            Try
                Directory.CreateDirectory(defaultPath)
                MAIN_PROJECT_PATH = defaultPath
            Catch ex As Exception
                MsgBox("Could not create the project folder: " & ex.Message, MsgBoxStyle.Critical)
                Return False
            End Try
        End If

        Try
            My.Computer.Registry.SetValue("HKEY_CURRENT_USER\" & MAIN_REG_KEY,
                                      "DefaultProjectPath", MAIN_PROJECT_PATH)
        Catch ex As Exception
            MsgBox("Could not save the project path: " & ex.Message, MsgBoxStyle.Exclamation)
        End Try

        Return True
    End Function

    Public Sub ChangeProjectPath(Optional reload As Boolean = True)
        Using fbd As New FolderBrowserDialog()
            fbd.Description = "Select the folder for Simple Image Editor projects"

            If fbd.ShowDialog(Me) <> DialogResult.OK Then Return

            Dim target As String = fbd.SelectedPath

            If Not Directory.Exists(target) Then
                Try
                    Directory.CreateDirectory(target)
                Catch ex As Exception
                    MsgBox("Failed to create the folder: " & ex.Message, MsgBoxStyle.Critical)
                    Return
                End Try
            End If

            MAIN_PROJECT_PATH = target

            Try
                My.Computer.Registry.SetValue("HKEY_CURRENT_USER\" & MAIN_REG_KEY,
                                              "DefaultProjectPath", MAIN_PROJECT_PATH)
            Catch ex As Exception
                MsgBox("Could not save the project path: " & ex.Message, MsgBoxStyle.Exclamation)
            End Try

            If reload Then LoadProjects()
        End Using
    End Sub

    Private Sub btnChangeExtension_Click(sender As Object, e As EventArgs) Handles btnChangeExtension.Click
        ChangePreferredExtension()
    End Sub

    Public Sub ChangePreferredExtension()
        Dim current As String = If(String.IsNullOrWhiteSpace(PREFERED_EXTENTION), "sie", PREFERED_EXTENTION)
        Dim input As String = InputBox("Type the new default extension (without the dot):", "Change Default Extension", current)

        If String.IsNullOrWhiteSpace(input) Then Return

        ' Očisti vstup
        input = input.Trim().TrimStart("."c).ToLower()

        ' Základní kontrola – ať to není prázdné a neobsahuje nepovolené znaky
        If input.Length = 0 OrElse input.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 Then
            MsgBox("Invalid extension name.", MsgBoxStyle.Exclamation, "Change Default Extension")
            Return
        End If

        PREFERED_EXTENTION = input

        Try
            My.Computer.Registry.SetValue("HKEY_CURRENT_USER\" & MAIN_REG_KEY,
                                      "PreferedExtention", PREFERED_EXTENTION)
        Catch ex As Exception
            MsgBox("Could not save the extension: " & ex.Message, MsgBoxStyle.Exclamation)
            Return
        End Try

        ' Obnov seznam projektů s novou příponou
        LoadProjects()
    End Sub

    Private Sub btnChangePath_Click(sender As Object, e As EventArgs) Handles btnChangePath.Click
        ChangeProjectPath()
    End Sub

    Private Sub btnNewProject_Click(sender As Object, e As EventArgs) Handles btnNewProject.Click
        If Not EnsureProjectPath() Then Return

        Dim name As String = InputBox("Type the name of the new project:", "New Project")
        If String.IsNullOrWhiteSpace(name) Then Return

        For Each invalid As Char In Path.GetInvalidFileNameChars()
            name = name.Replace(invalid, "_"c)
        Next

        Dim projectDir As String = Path.Combine(MAIN_PROJECT_PATH, name)
        If Directory.Exists(projectDir) Then
            MsgBox("A project with that name already exists.", MsgBoxStyle.Exclamation, "New Project")
            Return
        End If

        Dim extension As String = PREFERED_EXTENTION
        If String.IsNullOrWhiteSpace(extension) Then extension = "sie"
        extension = extension.TrimStart("."c)

        Dim projectFile As String = Path.Combine(projectDir, name & "." & extension)
        Dim content As String =
            "<!--This Document is generated by GameMaker, if you edit it by hand then you do so at your own risk!-->" & Environment.NewLine &
            "<assets>" & Environment.NewLine &
            "  <Configs name=""configs"">" & Environment.NewLine &
            "    <Config>Configs\Default</Config>" & Environment.NewLine &
            "  </Configs>" & Environment.NewLine &
            "  <NewExtensions/>" & Environment.NewLine &
            "  <sounds name=""sound""/>" & Environment.NewLine &
            "  <sprites name=""sprites""/>" & Environment.NewLine &
            "  <backgrounds name=""background""/>" & Environment.NewLine &
            "  <paths name=""paths""/>" & Environment.NewLine &
            "  <help>" & Environment.NewLine &
            "    <rtf>help.rtf</rtf>" & Environment.NewLine &
            "  </help>" & Environment.NewLine &
            "</assets>"

        Try
            Directory.CreateDirectory(projectDir)
            Directory.CreateDirectory(Path.Combine(projectDir, "sprites", "images"))
            File.WriteAllText(projectFile, content)
        Catch ex As Exception
            MsgBox("Could not create the project: " & ex.Message, MsgBoxStyle.Critical, "New Project")
            Return
        End Try

        LoadProjects()

        For Each item As ListViewItem In ListView1.Items
            If String.Equals(Path.GetFileNameWithoutExtension(CStr(item.Tag)), name, StringComparison.OrdinalIgnoreCase) Then
                item.Selected = True
                item.Focused = True
                ListView1.EnsureVisible(item.Index)
                Exit For
            End If
        Next
    End Sub

    Public Function LoadProjects() As Integer
        ListView1.Clear()

        ' Registry check
        Dim exists As Boolean = False
        If My.Computer.Registry.CurrentUser.OpenSubKey(MAIN_REG_KEY, True) IsNot Nothing Then exists = True

        If Not exists Then
            Try
                My.Computer.Registry.CurrentUser.CreateSubKey(MAIN_REG_KEY)

                My.Computer.Registry.SetValue("HKEY_CURRENT_USER\" & MAIN_REG_KEY, "DefaultProjectPath", "")
                My.Computer.Registry.SetValue("HKEY_CURRENT_USER\" & MAIN_REG_KEY, "PreferedExtention", "")
            Catch ex As Exception
                MsgBox(ex.Message, MsgBoxStyle.Critical)
                Return False
            End Try
        End If

        If Not EnsureProjectPath() Then Return False

        ' Load settings from registry
        If exists Then
            MAIN_PROJECT_PATH = My.Computer.Registry.GetValue("HKEY_CURRENT_USER\" & MAIN_REG_KEY, "DefaultProjectPath", "").ToString
            PREFERED_EXTENTION = My.Computer.Registry.GetValue("HKEY_CURRENT_USER\" & MAIN_REG_KEY, "PreferedExtention", "sie").ToString
        End If

        If Not Directory.Exists(MAIN_PROJECT_PATH) Then
            Select Case MessageBox.Show($"Simple Image Editor couldn't load projects from path: ""{MAIN_PROJECT_PATH}"".{Environment.NewLine}Do you want to update the path so the program can load projects?", "Path not found.", MessageBoxButtons.YesNo, MessageBoxIcon.Warning)
                Case DialogResult.Yes
                    Dim fbd As New FolderBrowserDialog

                    If fbd.ShowDialog Then
                        If Directory.Exists(fbd.SelectedPath) Then
                            MAIN_PROJECT_PATH = fbd.SelectedPath

                            My.Computer.Registry.SetValue("HKEY_CURRENT_USER\" & MAIN_REG_KEY, "DefaultProjectPath", MAIN_PROJECT_PATH)
                        Else
                            MsgBox("Failed to load project paths.", MsgBoxStyle.Critical)
                            Return False
                        End If
                    End If

                Case DialogResult.No
                    MsgBox("Failed to load project paths.", MsgBoxStyle.Critical)
                    Return False
            End Select
        End If

        If String.IsNullOrWhiteSpace(PREFERED_EXTENTION) Then
            If MessageBox.Show($"Failed to load default extention: Invalid name ""{PREFERED_EXTENTION}""" & Environment.NewLine & "Do you want to set your default extention now?", "Extention loading failed", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) = DialogResult.Yes Then
0:
                Dim s As String = InputBox("Type a custom extention you want to load.", "Extention set up")

                If s.StartsWith(".") Then
                    s = s.TrimStart("."c)
                End If

                s = s.ToLower

                PREFERED_EXTENTION = s

                My.Computer.Registry.SetValue("HKEY_CURRENT_USER\" & MAIN_REG_KEY, "PreferedExtention", PREFERED_EXTENTION)
            Else
                Return False
            End If
        End If

        ' Files loading
        '' 1. Gather directories
        Dim validpaths As New List(Of String)

        If Directory.Exists(MAIN_PROJECT_PATH) Then
            Dim naturalSort As New NaturalStringComparer()

            For Each dr As String In Directory.GetDirectories(MAIN_PROJECT_PATH).OrderBy(Function(d) Path.GetFileName(d), naturalSort)

                ' When it has no custom extention file, it is clearly not
                ' a project, so skip
                For Each fi As String In Directory.GetFiles(dr)

                    Dim combinedp As String = Path.GetExtension(fi).ToLower
                    Dim finalstr As String = combinedp.TrimStart("."c)

                    If finalstr = PREFERED_EXTENTION.ToLower Then

                        validpaths.Add(fi)
                    End If
                Next
            Next
        End If

        '' 2. Loading info

        ' Check if we found any projects inside
        ' (everything here is written by KRR1751)

        If validpaths.Count = 0 Then
            Return 2 ' 2 - No files found.
        Else
            For Each vp As String In validpaths
                Dim vpInfo As New FileInfo(vp)

                Dim LVI As New ListViewItem(vpInfo.Name)
                With LVI
                    .Tag = vp
                    .ImageKey = "project"
                End With

                ListView1.Items.Add(LVI)
            Next
        End If

        Return True
    End Function
End Class
