Imports System.Drawing.Imaging
Imports System.IO
Imports System.Xml.Linq

Public Class PreviewForm
    Private currentSprite As SpriteData = Nothing
    Private currentFrame As Integer = 0
    Private animTimer As Timer = Nothing

    Private Sub PreviewForm_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        currentSprite = TryCast(Me.Tag, SpriteData)

        If currentSprite Is Nothing Then
            Me.Close()
            Return
        End If

        InitForm()
    End Sub

    Private Sub InitForm()
        Me.KeyPreview = True
        txtName.Text = currentSprite.Name
        Me.Text = "Preview - " & currentSprite.Name

        btnPreviousFrame.Image = StockIcons.GetIconFromLib("imageres.dll", 284)
        btnNextFrame.Image = StockIcons.GetIconFromLib("imageres.dll", 285)
        pbPreview.SizeMode = PictureBoxSizeMode.AutoSize

        ' Animation is off until the Play button is pressed.
        animTimer = New Timer()
        animTimer.Interval = AnimationInterval()
        AddHandler animTimer.Tick, AddressOf AnimationTimer_Tick

        currentFrame = 0
        ShowCurrentFrame()
    End Sub

    Private Sub ShowCurrentFrame()
        Dim framePath As String = GetCurrentFramePath()

        Dim color1 As Color = Color.LightGray
        Dim color2 As Color = Color.White
        Dim squareSize As Integer = 16
        ImagePreviewHelpers.GetCheckerSettings(color1, color2, squareSize)

        Dim frameImage As Bitmap = Nothing
        Dim stamp As Long = -1
        If framePath IsNot Nothing AndAlso Not ProjectForm.GetStagedFrame(framePath, frameImage, stamp) Then
            frameImage = ImagePreviewHelpers.LoadBitmapUnlocked(framePath)
        End If
        Try
            Dim imageWidth As Integer = If(frameImage IsNot Nothing, frameImage.Width, 64)
            Dim imageHeight As Integer = If(frameImage IsNot Nothing, frameImage.Height, 64)
            Dim preview As Bitmap = ImagePreviewHelpers.CreatePreviewImage(frameImage, imageWidth, imageHeight, color1, color2, squareSize)
            Dim oldImage As Image = pbPreview.Image
            pbPreview.Image = preview
            If oldImage IsNot Nothing Then oldImage.Dispose()
        Finally
            If frameImage IsNot Nothing Then frameImage.Dispose()
        End Try

        Dim hasFrames As Boolean = (currentSprite IsNot Nothing AndAlso currentSprite.Frames IsNot Nothing AndAlso currentSprite.Frames.Count > 0)

        btnPreviousFrame.Enabled = hasFrames AndAlso currentFrame > 0
        btnNextFrame.Enabled = hasFrames AndAlso currentFrame < currentSprite.Frames.Count - 1
        btnEditFrame.Enabled = Not String.IsNullOrEmpty(framePath) AndAlso File.Exists(framePath)

        Dim frameInfo As String = If(hasFrames, (currentFrame + 1).ToString() & " / " & currentSprite.Frames.Count.ToString(), "0 / 0")
        Label2.Text = "Info:" & Environment.NewLine &
                      "Frame: " & frameInfo & Environment.NewLine &
                      If(framePath Is Nothing, String.Empty, Path.GetFileName(framePath))
    End Sub

    Private Function GetCurrentFramePath() As String
        If currentSprite Is Nothing OrElse currentSprite.Frames Is Nothing OrElse currentSprite.Frames.Count = 0 Then Return Nothing

        If currentFrame >= 0 AndAlso currentFrame < currentSprite.Frames.Count Then
            Dim path As String = currentSprite.Frames(currentFrame)
            If Not String.IsNullOrEmpty(path) AndAlso (File.Exists(path) OrElse ProjectForm.HasStagedFrame(path)) Then Return path
        End If

        ' The referenced first frame may be gone (e.g. after renaming); show
        ' the first frame that actually exists instead of a blank preview.
        For i As Integer = 0 To currentSprite.Frames.Count - 1
            Dim path As String = currentSprite.Frames(i)
            If Not String.IsNullOrEmpty(path) AndAlso (File.Exists(path) OrElse ProjectForm.HasStagedFrame(path)) Then
                currentFrame = i
                Return path
            End If
        Next

        Return Nothing
    End Function

    ' Re-read the frame from disk whenever the form is shown again, so edits
    ' made in Form1 are visible here without reopening the preview.
    Private Sub PreviewForm_Activated(sender As Object, e As EventArgs) Handles Me.Activated
        If currentSprite IsNot Nothing Then ShowCurrentFrame()
    End Sub

    Private Sub btnPreviousFrame_Click(sender As Object, e As EventArgs) Handles btnPreviousFrame.Click
        If currentFrame > 0 Then
            currentFrame -= 1
            ShowCurrentFrame()
        End If
    End Sub

    Private Sub btnNextFrame_Click(sender As Object, e As EventArgs) Handles btnNextFrame.Click
        If currentSprite Is Nothing OrElse currentSprite.Frames Is Nothing Then Return
        If currentFrame < currentSprite.Frames.Count - 1 Then
            currentFrame += 1
            ShowCurrentFrame()
        End If
    End Sub

    Private Sub btnEditFrame_Click(sender As Object, e As EventArgs) Handles btnEditFrame.Click
        Dim framePath As String = GetCurrentFramePath()
        If String.IsNullOrEmpty(framePath) OrElse Not File.Exists(framePath) Then Return

        ' No Owner is assigned here: setting both Owner and Show(Me) used to
        ' raise "A circular control reference has been made" on line 99.
        Dim editorForm As New Form1 With {
            .CurrentLoadedImage = framePath,
            .CurrentLoadedSprite = currentSprite
        }

        AddHandler editorForm.FormClosed,
            Sub(s, args)
                If Not Me.IsDisposed Then
                    Me.Show()
                    ShowCurrentFrame()
                End If
            End Sub

        Me.Hide()
        editorForm.Show()
    End Sub

    ' Renaming the name box updates the sprite file, its frame files, the GMX
    ' references and the MainEditor tree label.
    Private Sub ApplySpriteRename()
        If currentSprite Is Nothing OrElse animTimer IsNot Nothing AndAlso animTimer.Enabled Then Return

        Dim newName As String = txtName.Text.Trim()
        If String.IsNullOrEmpty(newName) OrElse newName = currentSprite.Name Then Return
        If String.IsNullOrEmpty(currentSprite.Path) OrElse Not File.Exists(currentSprite.Path) Then
            txtName.Text = currentSprite.Name
            Return
        End If

        Dim oldName As String = currentSprite.Name
        Dim oldPath As String = currentSprite.Path
        Dim folder As String = Path.GetDirectoryName(oldPath)
        Dim newPath As String = Path.Combine(folder, newName & ".sprite.gmx")

        If Not String.Equals(oldPath, newPath, StringComparison.OrdinalIgnoreCase) AndAlso File.Exists(newPath) Then
            MsgBox("A sprite with that name already exists.", MsgBoxStyle.Exclamation, "Rename failed")
            txtName.Text = oldName
            Return
        End If

        Try
            If Not String.Equals(oldPath, newPath, StringComparison.OrdinalIgnoreCase) Then
                File.Move(oldPath, newPath)
            End If

            Dim imagesFolder As String = Path.Combine(folder, "images")
            For i As Integer = 0 To currentSprite.Frames.Count - 1
                Dim oldFrame As String = currentSprite.Frames(i)
                Dim extension As String = Path.GetExtension(oldFrame)
                If String.IsNullOrEmpty(extension) Then extension = ".png"
                Dim newFrame As String = Path.Combine(imagesFolder, newName & "_" & (i + 1).ToString() & extension)

                If Not String.Equals(oldFrame, newFrame, StringComparison.OrdinalIgnoreCase) AndAlso File.Exists(oldFrame) Then
                    If File.Exists(newFrame) Then File.Delete(newFrame)
                    File.Move(oldFrame, newFrame)
                End If
                currentSprite.Frames(i) = newFrame
            Next

            Dim doc As XDocument = XDocument.Load(newPath, LoadOptions.PreserveWhitespace)
            Dim framesElement As XElement = doc.Descendants("frames").FirstOrDefault()
            If framesElement IsNot Nothing Then
                framesElement.RemoveNodes()
                For i As Integer = 0 To currentSprite.Frames.Count - 1
                    Dim relative As String = "images\" & newName & "_" & (i + 1).ToString() & Path.GetExtension(currentSprite.Frames(i))
                    framesElement.Add(New XElement("frame", relative, New XAttribute("index", i.ToString())))
                Next
                doc.Save(newPath)
            End If

            currentSprite.Name = newName
            currentSprite.Path = newPath
            Me.Text = "Preview - " & newName
            MainEditor.RenameSpriteNode(currentSprite, newName)
        Catch ex As Exception
            MsgBox("Could not rename sprite: " & ex.Message, MsgBoxStyle.Exclamation, "Rename failed")
            txtName.Text = currentSprite.Name
        End Try
    End Sub

    Private Sub txtName_Leave(sender As Object, e As EventArgs) Handles txtName.Leave
        ApplySpriteRename()
    End Sub

    Private Sub txtName_KeyDown(sender As Object, e As KeyEventArgs) Handles txtName.KeyDown
        If e.KeyCode = Keys.Enter Then
            ApplySpriteRename()
            e.Handled = True
        End If
    End Sub

    Private Function AnimationInterval() As Integer
        Dim fps As Integer = CInt(nudFPS.Value)
        If fps < 1 Then fps = 1
        Return Math.Max(1, CInt(1000 / fps))
    End Function

    Private Sub btnPlayAnimation_Click(sender As Object, e As EventArgs) Handles btnPlayAnimation.Click
        If animTimer Is Nothing Then Return
        animTimer.Enabled = Not animTimer.Enabled
    End Sub

    Private Sub nudFPS_ValueChanged(sender As Object, e As EventArgs) Handles nudFPS.ValueChanged
        If animTimer IsNot Nothing Then animTimer.Interval = AnimationInterval()
    End Sub

    Private Sub AnimationTimer_Tick(sender As Object, e As EventArgs)
        If currentSprite Is Nothing OrElse currentSprite.Frames Is Nothing OrElse currentSprite.Frames.Count = 0 Then
            animTimer.Stop()
            Return
        End If

        currentFrame = (currentFrame + 1) Mod currentSprite.Frames.Count
        ShowCurrentFrame()
    End Sub

    Private Sub PreviewForm_KeyDown(sender As Object, e As KeyEventArgs) Handles Me.KeyDown
        If Not e.Control Then Return

        If e.KeyCode = Keys.C Then
            CopyCurrentFrame()
            e.Handled = True
        ElseIf e.KeyCode = Keys.X Then
            If CopyCurrentFrame() Then RemoveCurrentFrame()
            e.Handled = True
        ElseIf e.KeyCode = Keys.V Then
            PasteFrame()
            e.Handled = True
        End If
    End Sub

    Private Function CopyCurrentFrame() As Boolean
        Dim framePath As String = GetCurrentFramePath()
        Dim image As Bitmap = Nothing
        Dim stamp As Long = -1

        If framePath IsNot Nothing Then
            If Not ProjectForm.GetStagedFrame(framePath, image, stamp) Then
                image = ImagePreviewHelpers.LoadBitmapUnlocked(framePath)
            End If
        End If
        If image Is Nothing Then Return False

        Try
            Dim data As New DataObject()
            data.SetData(DataFormats.Bitmap, True, image)

            Using ms As New MemoryStream()
                image.Save(ms, ImageFormat.Png)
                data.SetData("PNG", False, ms)
                Clipboard.SetDataObject(data, True)
            End Using
        Finally
            image.Dispose()
        End Try
        Return True
    End Function

    Private Sub RemoveCurrentFrame()
        If currentSprite Is Nothing OrElse currentSprite.Frames Is Nothing Then Return
        If currentFrame < 0 OrElse currentFrame >= currentSprite.Frames.Count Then Return

        currentSprite.Frames.RemoveAt(currentFrame)
        If currentFrame >= currentSprite.Frames.Count Then currentFrame = currentSprite.Frames.Count - 1
        ShowCurrentFrame()
    End Sub

    Private Sub PasteFrame()
        Dim source As Image = Nothing
        Try
            If Clipboard.ContainsData("PNG") Then
                Dim ms As MemoryStream = TryCast(Clipboard.GetData("PNG"), MemoryStream)
                If ms IsNot Nothing Then source = Image.FromStream(ms)
            ElseIf Clipboard.ContainsImage() Then
                source = Clipboard.GetImage()
            End If
        Catch
        End Try
        If source Is Nothing Then Return

        If currentSprite Is Nothing OrElse String.IsNullOrEmpty(currentSprite.Path) Then
            source.Dispose()
            Return
        End If

        Dim folder As String = Path.Combine(Path.GetDirectoryName(currentSprite.Path), "images")
        If Not Directory.Exists(folder) Then Directory.CreateDirectory(folder)

        Dim baseName As String = Path.GetFileNameWithoutExtension(currentSprite.Path)
        If baseName.EndsWith(".sprite", StringComparison.OrdinalIgnoreCase) Then
            baseName = baseName.Substring(0, baseName.Length - ".sprite".Length)
        End If

        Dim maxIndex As Integer = -1
        For Each framePathItem As String In currentSprite.Frames
            Dim name As String = Path.GetFileNameWithoutExtension(framePathItem)
            If name.StartsWith(baseName & "_", StringComparison.OrdinalIgnoreCase) Then
                Dim suffix As String = name.Substring(baseName.Length + 1)
                Dim value As Integer = 0
                If Integer.TryParse(suffix, value) AndAlso value > maxIndex Then maxIndex = value
            End If
        Next

        Dim framePath As String = Path.Combine(folder, baseName & "_" & (maxIndex + 1).ToString() & ".png")
        Dim copy As New Bitmap(source)
        source.Dispose()
        Try
            copy.Save(framePath, ImageFormat.Png)
        Finally
            copy.Dispose()
        End Try

        Dim insertAt As Integer = If(currentFrame >= 0, currentFrame + 1, currentSprite.Frames.Count)
        currentSprite.Frames.Insert(insertAt, framePath)
        currentFrame = insertAt
        ShowCurrentFrame()
    End Sub

    Private Sub btnLoad_Click(sender As Object, e As EventArgs) Handles btnLoad.Click
        If pbPreview.Image IsNot Nothing Then

            If MsgBox("This sprite already contains images and by loading new image will discard them all." & Environment.NewLine & "Are you sure do you want to continue?", MsgBoxStyle.YesNo, "Confirm override") = MsgBoxResult.Yes Then

                Dim ofd As New OpenFileDialog With {
                .FileName = "",
                .Filter = "Images (*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.tif;*.tiff)|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.tif;*.tiff|All files (*.*)|*.*"}

                If ofd.ShowDialog(Me) = DialogResult.OK Then
                    Dim framePath As String = GetCurrentFramePath()
                    If String.IsNullOrEmpty(framePath) Then Return

                    Try
                        Using loaded As Image = Image.FromFile(ofd.FileName)
                            Dim replacement As New Bitmap(loaded)

                            If ProjectForm.HasStagedFrame(framePath) Then
                                ProjectForm.StageEditedFrame(framePath, replacement)
                            Else
                                replacement.Save(framePath, ImageFormat.Png)
                            End If

                            replacement.Dispose()
                        End Using

                        ShowCurrentFrame()
                    Catch ex As Exception
                        MsgBox("Could not load image: " & ex.Message, MsgBoxStyle.Exclamation, "Load Image")
                    End Try
                End If
            End If
        End If
    End Sub

    Private Sub btnEdit_Click(sender As Object, e As EventArgs) Handles btnEdit.Click
        Dim newEF As New ProjectForm

        newEF.Owner = Me
        newEF.Tag = Me.Tag

        newEF.Show()
    End Sub

    Private Sub PreviewForm_FormClosing(sender As Object, e As FormClosingEventArgs) Handles Me.FormClosing
        If animTimer IsNot Nothing Then
            animTimer.Stop()
            animTimer.Dispose()
            animTimer = Nothing
        End If

        ' Session history belongs to this preview session; drop it on exit.
        Form1.ClearFrameHistoryStore()
    End Sub
End Class
