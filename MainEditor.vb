Imports System.Drawing.Drawing2D
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Xml.Linq

Public Class MainEditor
    Public IsMDIEnabled As Boolean = True

    Public CurrentLoadedProject As IProject = Nothing
    Public CurrentLoadedProjectName As String = String.Empty

    ' Shared so any form can sort names like "sprite2" before "sprite10".
    Public Shared ReadOnly NaturalSort As New NaturalStringComparer()

    Private treeIcons As ImageList = Nothing
    Private spriteContextMenu As ContextMenuStrip = Nothing
    Private addSpriteMenuItem As ToolStripMenuItem = Nothing

    Public Property PREFERED_EXTENTION As String
        Get
            Return StartForm.PREFERED_EXTENTION
        End Get
        Set(value As String)
            StartForm.PREFERED_EXTENTION = value
        End Set

    End Property

    Private Sub NewProjectToolStripMenuItem_Click(sender As Object, e As EventArgs) Handles NewProjectToolStripMenuItem.Click

    End Sub

    Private Sub CheckBox1_CheckedChanged(sender As Object, e As EventArgs) Handles CheckBox1.CheckedChanged
        SetMDIMode(CheckBox1.Checked)
    End Sub

    ' Moves every open PreviewForm between MDI-child mode and owned-window mode.
    ' The old version compared OwnedForms.Count against MdiChildren and then did
    ' the opposite of what the flag said, so nothing ever switched correctly.
    ' Collections are snapshotted because changing MdiParent/Owner mutates them.
    Public Sub SetMDIMode(enabled As Boolean)
        IsMDIEnabled = enabled

        If enabled Then
            For Each frm As Form In Me.OwnedForms.ToArray()
                If TypeOf frm Is PreviewForm Then
                    frm.Owner = Nothing
                    frm.MdiParent = Me
                End If
            Next
        Else
            For Each frm As Form In Me.MdiChildren.ToArray()
                frm.MdiParent = Nothing
                frm.Owner = Me
            Next
        End If
    End Sub

    Private Sub MainEditor_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        Me.Enabled = False
        CheckBox1.Checked = IsMDIEnabled
        LoadIcons()
    End Sub

    ' Closing the main window first closes every editor/preview window so their
    ' own "save changes?" prompts run. If any of them cancels, MainEditor stays
    ' open. Once none are left, the app exits normally.
    Private Sub MainEditor_FormClosing(sender As Object, e As FormClosingEventArgs) Handles Me.FormClosing
        If e.CloseReason = CloseReason.ApplicationExitCall Then Return

        Dim children As New List(Of Form)()
        For Each f As Form In Application.OpenForms
            If f IsNot Me AndAlso f.Visible Then children.Add(f)
        Next

        children.Sort(Function(a, b) FormCloseRank(a).CompareTo(FormCloseRank(b)))

        For Each child As Form In children
            child.Close()
            If Not child.IsDisposed Then
                e.Cancel = True
                Return
            End If
        Next
    End Sub

    Private Function FormCloseRank(f As Form) As Integer
        If TypeOf f Is Form1 Then Return 0
        If TypeOf f Is ProjectForm Then Return 1
        If TypeOf f Is PreviewForm Then Return 2
        Return 3
    End Function

    Public Sub LoadIcons()
        If treeIcons Is Nothing Then
            treeIcons = New ImageList()
            treeIcons.ImageSize = New Size(16, 16)
            treeIcons.ColorDepth = ColorDepth.Depth32Bit
            treeIcons.TransparentColor = Color.Transparent
        Else
            ' Discard thumbnails belonging to a previously loaded project.
            treeIcons.Images.Clear()
        End If

        Dim projectIcon As Bitmap = StockIcons.GetIconFromLib("shell32.dll", 3)
        If projectIcon IsNot Nothing Then treeIcons.Images.Add("project", projectIcon)

        Dim spriteIcon As Bitmap = StockIcons.GetIconFromLib("shell32.dll", 93)
        If spriteIcon IsNot Nothing Then treeIcons.Images.Add("sprite", spriteIcon)

        TreeView1.ImageList = treeIcons

        If spriteContextMenu Is Nothing Then
            spriteContextMenu = New ContextMenuStrip()
            addSpriteMenuItem = New ToolStripMenuItem("New Sprite")
            AddHandler addSpriteMenuItem.Click, AddressOf AddSpriteMenuItem_Click
            spriteContextMenu.Items.Add(addSpriteMenuItem)
            TreeView1.ContextMenuStrip = spriteContextMenu
        End If

        NewProjectToolStripMenuItem.Image = StockIcons.GetIconFromLib("shell32.dll", 0)
        LoadProjectsFromFileToolStripMenuItem.Image = StockIcons.GetIconFromLib("shell32.dll", 266)
        SaveProjectsToolStripMenuItem.Image = StockIcons.GetIconFromLib("shell32.dll", 258)
    End Sub

    Private Sub MainEditor_Shown(sender As Object, e As EventArgs) Handles Me.Shown
        If CurrentLoadedProject Is Nothing Then
            Select Case StartForm.ShowDialog(Me)
                Case DialogResult.Cancel
                    End
                Case DialogResult.OK
                    If String.IsNullOrEmpty(CurrentLoadedProjectName) AndAlso File.Exists(CurrentLoadedProjectName) Then
                        MsgBox($"Failed to load the selected project: ""{CurrentLoadedProjectName}"". Program cannot continue")
                        End
                    Else
                        ' Project info creation:
                        Dim fi As New FileInfo(CurrentLoadedProjectName)

                        Dim newproject As New IProject With {
                            .Name = GetProjectName(fi.FullName),
                            .Path = fi.FullName,
                            .Sprites = LoadSprites(fi.DirectoryName)}


                        Me.Enabled = True
                        LoadProject(newproject)
                    End If
            End Select
        End If
    End Sub

    ' Loads list of sprites a project has:
    Public Function LoadSprites(filename As String) As List(Of SpriteData)
        Dim sprlist As New List(Of SpriteData)

        ' Read <sprites name="..."> from the .project.gmx file instead of
        ' assuming the folder is always called "sprites".
        Dim sprPath As String = GetSpritesFolderName(filename)

        ' Checks if directory exists
        Dim finalPath As String = Path.Combine(filename, sprPath)

        If Directory.Exists(finalPath) Then

            ' Sort the files naturally: sprite2 comes before sprite10, not
            ' after sprite1. The default directory order is purely textual.
            Dim spriteFiles As String() = Directory.GetFiles(finalPath)
            Array.Sort(spriteFiles, Function(a, b) NaturalSort.Compare(Path.GetFileName(a), Path.GetFileName(b)))

            For Each sprt As String In spriteFiles
                Dim fi As New FileInfo(sprt)

                If fi.Extension.ToLower = "." & PREFERED_EXTENTION.ToLower Then
                    Dim newSpr As New SpriteData

                    With newSpr
                        .Name = GetSpriteName(sprt)
                        .Path = sprt
                        .Frames = GetSpriteFrames(sprt)
                    End With

                    sprlist.Add(newSpr)
                End If
            Next
        Else
            MsgBox($"No sprites hasn't been found in: {finalPath}")
        End If

        Return sprlist
    End Function

    Public Function GetSpriteFrames(filename As String) As List(Of String)
        Dim framePaths As New List(Of String)

        If String.IsNullOrWhiteSpace(filename) OrElse Not File.Exists(filename) Then
            Return framePaths
        End If

        ' A GameMaker GMX sprite file is plain-text XML. Each <frame> holds a
        ' path relative to the sprite file, e.g. "images\sprite3_0.png".
        Try
            Dim doc As XDocument = XDocument.Load(filename)
            Dim spriteDir As String = Path.GetDirectoryName(filename)

            Dim frames = From frameElement In doc.Descendants("frame")
                         Let pathValue As String = frameElement.Value.Trim()
                         Where Not String.IsNullOrEmpty(pathValue)
                         Let indexValue As Integer = ParseFrameIndex(frameElement.Attribute("index"))
                         Order By indexValue
                         Select pathValue

            For Each framePath As String In frames
                If Path.IsPathRooted(framePath) Then
                    framePaths.Add(framePath)
                Else
                    framePaths.Add(Path.Combine(spriteDir, framePath))
                End If
            Next
        Catch ex As Exception
            framePaths.Clear()
        End Try

        ' Fallback for sprites with no <frame> nodes - or with stale paths
        ' pointing at renamed files - using the images that are really there.
        If framePaths.Count = 0 OrElse framePaths.Exists(Function(p) Not File.Exists(p)) Then
            framePaths.Clear()

            Dim imagesDir As String = Path.Combine(Path.GetDirectoryName(filename), "images")
            If Directory.Exists(imagesDir) Then
                Dim prefix As String = GetSpriteName(filename) & "_"
                Dim candidates As String() = Directory.GetFiles(imagesDir, prefix & "*.png")
                Array.Sort(candidates, Function(a, b) NaturalSort.Compare(Path.GetFileName(a), Path.GetFileName(b)))
                framePaths.AddRange(candidates)
            End If
        End If

        Return framePaths
    End Function

    Private Function ParseFrameIndex(indexAttr As XAttribute) As Integer
        If indexAttr Is Nothing Then Return Integer.MaxValue

        Dim value As Integer = 0
        If Integer.TryParse(indexAttr.Value, value) Then Return value
        Return Integer.MaxValue
    End Function

    ' "sprite1.sprite.gmx" should be shown as "sprite1", not "sprite1.sprite".
    Private Function GetSpriteName(filename As String) As String
        Dim name As String = Path.GetFileNameWithoutExtension(filename)
        If name.EndsWith(".sprite", StringComparison.OrdinalIgnoreCase) Then
            name = name.Substring(0, name.Length - ".sprite".Length)
        End If
        Return name
    End Function

    ' "Project1.project.gmx" -> "Project1" for the tree's root node.
    Private Function GetProjectName(filename As String) As String
        If String.IsNullOrEmpty(filename) Then Return String.Empty

        Dim name As String = Path.GetFileNameWithoutExtension(filename)
        If name.EndsWith(".project", StringComparison.OrdinalIgnoreCase) Then
            name = name.Substring(0, name.Length - ".project".Length)
        End If
        Return name
    End Function

    ' Reads the actual sprites directory from the project file. Falls back to
    ' "sprites" when the file is missing or malformed.
    Private Function GetSpritesFolderName(projectDir As String) As String
        Dim fallback As String = "sprites"

        If String.IsNullOrWhiteSpace(projectDir) OrElse Not Directory.Exists(projectDir) Then Return fallback

        Try
            Dim projectFiles As String() = Directory.GetFiles(projectDir, "*.project.gmx")
            If projectFiles.Length = 0 Then Return fallback

            Dim doc As XDocument = XDocument.Load(projectFiles(0))
            Dim spritesElement As XElement = doc.Descendants("sprites").FirstOrDefault()
            If spritesElement IsNot Nothing Then
                Dim nameAttr As XAttribute = spritesElement.Attribute("name")
                If nameAttr IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(nameAttr.Value) Then
                    Return nameAttr.Value
                End If
            End If
        Catch ex As Exception
            ' Keep the conventional name.
        End Try

        Return fallback
    End Function

    ' One tiny thumbnail of the first frame keeps the tree light: only a single
    ' frame is decoded and the stored image is at most the ImageList's size.
    Private Function CreateSpriteThumbnail(imagePath As String) As Bitmap
        If String.IsNullOrWhiteSpace(imagePath) OrElse Not File.Exists(imagePath) Then Return Nothing

        Try
            Using img As Image = Image.FromFile(imagePath)
                If img.Width < 1 OrElse img.Height < 1 Then Return Nothing

                Dim thumbSize As Integer = treeIcons.ImageSize.Width
                Dim scale As Single = Math.Min(CSng(thumbSize) / CSng(img.Width), CSng(thumbSize) / CSng(img.Height))
                Dim thumbWidth As Integer = Math.Max(1, CInt(Math.Floor(img.Width * scale)))
                Dim thumbHeight As Integer = Math.Max(1, CInt(Math.Floor(img.Height * scale)))

                Dim thumb As New Bitmap(thumbSize, thumbSize)
                Using g As Graphics = Graphics.FromImage(thumb)
                    g.Clear(Color.Transparent)
                    g.InterpolationMode = InterpolationMode.NearestNeighbor
                    g.PixelOffsetMode = PixelOffsetMode.Half
                    g.DrawImage(img, (thumbSize - thumbWidth) \ 2, (thumbSize - thumbHeight) \ 2, thumbWidth, thumbHeight)
                End Using

                Return thumb
            End Using
        Catch ex As Exception
            Return Nothing
        End Try
    End Function

    Public Sub LoadProject(projectname As IProject)
        ' Load sprites into TreeView
        TreeView1.Nodes.Clear()
        LoadIcons() ' rebuild the image list, dropping old thumbnails

        CurrentLoadedProject = projectname

        '' Creates a root node
        Dim rootnode As New TreeNode(GetProjectName(CurrentLoadedProject.Name))

        rootnode.ImageKey = "project"
        rootnode.SelectedImageKey = "project"

        '' Loads sprites - sorted naturally so 2 appears before 10
        If CurrentLoadedProject.Sprites IsNot Nothing Then
            Dim sortedSprites As List(Of SpriteData) = CurrentLoadedProject.Sprites.OrderBy(Function(s) s.Name, NaturalSort).ToList()

            For Each spr As SpriteData In sortedSprites
                Dim sprNode As New TreeNode(spr.Name)

                With sprNode
                    .Tag = spr
                    .ImageKey = "sprite"
                    .SelectedImageKey = "sprite"
                End With

                ' Mini-preview: one frame, downscaled to the ImageList size.
                Dim firstFrame As String = Nothing
                If spr.Frames IsNot Nothing AndAlso spr.Frames.Count > 0 Then firstFrame = spr.Frames(0)

                Dim thumb As Bitmap = CreateSpriteThumbnail(firstFrame)
                If thumb IsNot Nothing Then
                    Dim key As String = "thumb:" & spr.Path
                    If treeIcons.Images.ContainsKey(key) Then
                        thumb.Dispose()
                    Else
                        treeIcons.Images.Add(key, thumb)
                    End If

                    sprNode.ImageKey = key
                    sprNode.SelectedImageKey = key
                End If

                rootnode.Nodes.Add(sprNode)
            Next
        End If

        ' Final step to add the node
        TreeView1.Nodes.Add(rootnode)
        rootnode.Expand()
    End Sub

    ' Keeps the tree label in sync when PreviewForm renames a sprite.
    Public Shared Sub RenameSpriteNode(sprite As SpriteData, newName As String)
        For Each f As Form In Application.OpenForms
            If TypeOf f Is MainEditor Then
                Dim editor As MainEditor = DirectCast(f, MainEditor)
                If editor.TreeView1.Nodes.Count > 0 Then
                    For Each node As TreeNode In editor.TreeView1.Nodes(0).Nodes
                        If node.Tag Is sprite Then
                            node.Text = newName
                            Return
                        End If
                    Next
                End If
            End If
        Next
    End Sub

    Private Sub AddSpriteMenuItem_Click(sender As Object, e As EventArgs)
        If CurrentLoadedProject Is Nothing OrElse String.IsNullOrEmpty(CurrentLoadedProject.Path) Then Return

        Dim projectDir As String = Path.GetDirectoryName(CurrentLoadedProject.Path)
        Dim spritesDir As String = GetSpritesFolderName(projectDir)
        Dim imagesDir As String = Path.Combine(projectDir, spritesDir, "images")
        If Not Directory.Exists(imagesDir) Then Directory.CreateDirectory(imagesDir)

        Dim maxNumber As Integer = 0
        If CurrentLoadedProject.Sprites IsNot Nothing Then
            For Each spr As SpriteData In CurrentLoadedProject.Sprites
                Dim digits As String = String.Empty
                For i As Integer = spr.Name.Length - 1 To 0 Step -1
                    If Char.IsDigit(spr.Name(i)) Then
                        digits = spr.Name(i) & digits
                    Else
                        Exit For
                    End If
                Next
                Dim value As Integer = 0
                If Integer.TryParse(digits, value) AndAlso value > maxNumber Then maxNumber = value
            Next
        End If

        Dim newName As String = "sprite" & (maxNumber + 1).ToString()
        Dim spritePath As String = Path.Combine(projectDir, spritesDir, newName & ".sprite.gmx")
        Dim framePath As String = Path.Combine(imagesDir, newName & "_1.png")

        Dim width As Integer = 32
        Dim height As Integer = 32
        If CurrentLoadedProject.Sprites IsNot Nothing AndAlso CurrentLoadedProject.Sprites.Count > 0 Then
            Dim first As Bitmap = ImagePreviewHelpers.LoadBitmapUnlocked(CurrentLoadedProject.Sprites(0).Frames(0))
            If first IsNot Nothing Then
                width = first.Width
                height = first.Height
                first.Dispose()
            End If
        End If

        Dim blank As New Bitmap(width, height)
        Try
            Using g As Graphics = Graphics.FromImage(blank)
                g.Clear(Color.Transparent)
            End Using
            blank.Save(framePath, ImageFormat.Png)
        Finally
            blank.Dispose()
        End Try

        Dim xml As String = "<!--This Document is generated by GameMaker, if you edit it by hand then you do so at your own risk!-->" & Environment.NewLine &
                            "<sprite>" & Environment.NewLine &
                            "  <width>" & width.ToString() & "</width>" & Environment.NewLine &
                            "  <height>" & height.ToString() & "</height>" & Environment.NewLine &
                            "  <frames>" & Environment.NewLine &
                            "    <frame index=""0"">images\" & newName & "_1.png</frame>" & Environment.NewLine &
                            "  </frames>" & Environment.NewLine &
                            "</sprite>"
        File.WriteAllText(spritePath, xml)

        Dim sprite As New SpriteData With {
            .Name = newName,
            .Path = spritePath,
            .Frames = New List(Of String) From {framePath}
        }

        If CurrentLoadedProject.Sprites Is Nothing Then CurrentLoadedProject.Sprites = New List(Of SpriteData)()
        CurrentLoadedProject.Sprites.Add(sprite)

        If TreeView1.Nodes.Count > 0 Then
            Dim node As New TreeNode(newName) With {
                .Tag = sprite,
                .ImageKey = "sprite",
                .SelectedImageKey = "sprite"
            }
            TreeView1.Nodes(0).Nodes.Add(node)
            TreeView1.Nodes(0).Expand()
        End If

        ' Open the new sprite straight away in its preview window.
        Dim preview As New PreviewForm()
        preview.Tag = sprite

        If IsMDIEnabled Then
            preview.MdiParent = Me
        Else
            preview.Owner = Me
        End If

        preview.Show()
    End Sub

    Private Sub TreeView1_NodeMouseClick(sender As Object, e As TreeNodeMouseClickEventArgs) Handles TreeView1.NodeMouseClick
        If e.Button = MouseButtons.Right Then
            If addSpriteMenuItem IsNot Nothing Then
                addSpriteMenuItem.Visible = (e.Node.Tag Is Nothing)
            End If
            Return
        End If

        ' Root/project nodes have no SpriteData - don't spawn a preview for them.
        If TryCast(e.Node.Tag, SpriteData) Is Nothing Then Exit Sub

        ' Check if a window is already opened
        If IsMDIEnabled Then
            For Each mdi As PreviewForm In Me.MdiChildren
                ' Action when it has similar tag
                If e.Node.Tag Is mdi.Tag Then
                    mdi.Focus()
                    mdi.Activate()

                    Exit Sub
                End If
            Next
        Else
            For Each mdi As PreviewForm In Me.OwnedForms
                ' Action when it has similar tag
                If e.Node.Tag Is mdi.Tag Then
                    mdi.Focus()
                    mdi.Activate()

                    Exit Sub
                End If
            Next
        End If

        ' If no forms will be found, spawn new one
        Dim frmprv As New PreviewForm

        frmprv.Tag = e.Node.Tag

        If IsMDIEnabled Then
            frmprv.MdiParent = Me
        Else
            frmprv.Owner = Me
        End If

        frmprv.Show()
    End Sub
End Class

Public Class IProject
    Public Property Name As String
    Public Property Path As String
    Public Property Sprites As List(Of SpriteData)
End Class

Public Class SpriteData
    Public Property Name As String
    Public Property Path As String
    Public Property Frames As List(Of String)
End Class

' Compares strings containing numbers the way people expect:
' "sprite2" < "sprite10" instead of "sprite1" < "sprite10" < "sprite2".
Public Class NaturalStringComparer
    Implements IComparer(Of String)

    Public Function Compare(x As String, y As String) As Integer Implements IComparer(Of String).Compare
        If x Is Nothing Then Return If(y Is Nothing, 0, -1)
        If y Is Nothing Then Return 1

        Dim i As Integer = 0
        Dim j As Integer = 0

        While i < x.Length AndAlso j < y.Length
            If Char.IsDigit(x(i)) AndAlso Char.IsDigit(y(j)) Then
                ' Ignore leading zeros so "01" and "1" compare as equal numbers.
                Dim iStart As Integer = i
                While i < x.Length AndAlso x(i) = "0"c
                    i += 1
                End While
                Dim jStart As Integer = j
                While j < y.Length AndAlso y(j) = "0"c
                    j += 1
                End While

                Dim iEnd As Integer = i
                While iEnd < x.Length AndAlso Char.IsDigit(x(iEnd))
                    iEnd += 1
                End While
                Dim jEnd As Integer = j
                While jEnd < y.Length AndAlso Char.IsDigit(y(jEnd))
                    jEnd += 1
                End While

                Dim leftDigits As String = x.Substring(iStart, iEnd - iStart)
                Dim rightDigits As String = y.Substring(jStart, jEnd - jStart)

                If leftDigits.Length <> rightDigits.Length Then
                    Return leftDigits.Length.CompareTo(rightDigits.Length)
                End If

                Dim numberCompare As Integer = String.CompareOrdinal(leftDigits, rightDigits)
                If numberCompare <> 0 Then Return numberCompare

                i = iEnd
                j = jEnd
            Else
                Dim charCompare As Integer = Char.ToLowerInvariant(x(i)).CompareTo(Char.ToLowerInvariant(y(j)))
                If charCompare <> 0 Then Return charCompare

                i += 1
                j += 1
            End If
        End While

        Return x.Length.CompareTo(y.Length)
    End Function
End Class