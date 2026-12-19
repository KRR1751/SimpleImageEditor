Imports System.Drawing.Drawing2D
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Xml.Linq

Public Class ProjectForm

    <DllImport("uxtheme.dll", CharSet:=CharSet.Unicode)>
    Private Shared Function SetWindowTheme(hwnd As IntPtr, subAppName As String, subIdList As String) As Integer
    End Function

    Private frameIcons As ImageList = Nothing
    Private frameTimes As New Dictionary(Of String, DateTime)()
    Private framesReordered As Boolean = False
    Private pendingCanvasSize As Size? = Nothing

    ' After a list operation the arrows must keep showing the list history,
    ' even though the affected frame stays selected.
    Private showListHistory As Boolean = False
    Private programmaticSelection As Boolean = False
    Private lastClipboardState As String = ""
    Private infoLabel As ToolStripStatusLabel = Nothing
    Private animTimer As Timer = Nothing

    Private Class ProjectRememberedSettings
        Public Property WindowStateValue As FormWindowState = FormWindowState.Normal
        Public Property ShowPreview As Boolean = True
        Public Property CheckStates As New Dictionary(Of String, Boolean)()
        Public Property RadioStates As New Dictionary(Of String, Boolean)()
        Public Property Numerics As New Dictionary(Of String, Decimal)()
    End Class

    Private Shared rememberedProjectSettings As ProjectRememberedSettings = Nothing
    Private previewFrameIndex As Integer = -1

    ' Nothing is written to disk until Confirm. Frames changed in this form
    ' live here as images; the original list lets Close discard everything.
    Private frameImageCache As New Dictionary(Of String, Bitmap)()
    Private stagedStamps As New Dictionary(Of String, Long)()
    Private Shared stagedVersionCounter As Long = 0
    Private originalFrames As New List(Of String)()
    Private confirmedClose As Boolean = False

    ' Form1 needs the staged pixels while ProjectForm is open: those frames do
    ' not exist on disk until Confirm.
    Private Shared activeProjectForm As ProjectForm = Nothing

    Public Shared Function HasStagedFrame(path As String) As Boolean
        Return activeProjectForm IsNot Nothing AndAlso Not String.IsNullOrEmpty(path) AndAlso
               activeProjectForm.frameImageCache.ContainsKey(path)
    End Function

    Public Shared Function GetStagedFrame(path As String, ByRef image As Bitmap, ByRef stamp As Long) As Boolean
        image = Nothing
        stamp = -1
        If Not HasStagedFrame(path) Then Return False
        image = DirectCast(activeProjectForm.frameImageCache(path).Clone(), Bitmap)
        If activeProjectForm.stagedStamps.ContainsKey(path) Then stamp = activeProjectForm.stagedStamps(path)
        Return True
    End Function

    Public Shared Function GetStagedFrameStamp(path As String) As Long
        If HasStagedFrame(path) AndAlso activeProjectForm.stagedStamps.ContainsKey(path) Then
            Return activeProjectForm.stagedStamps(path)
        End If
        Return -1
    End Function

    Public Shared Sub StageEditedFrame(path As String, image As Bitmap)
        If activeProjectForm IsNot Nothing Then activeProjectForm.StageFrame(path, image)
    End Sub

    ' Form1's Confirm writes the edited frame to disk and removes it from RAM
    ' so the next open reads it from the file again.
    Public Shared Sub CommitStagedFrame(framePath As String)
        If activeProjectForm Is Nothing OrElse String.IsNullOrEmpty(framePath) Then Return

        Dim cache As Dictionary(Of String, Bitmap) = activeProjectForm.frameImageCache
        If Not cache.ContainsKey(framePath) Then Return

        If Not activeProjectForm.SaveStagedBitmap(cache(framePath), framePath) Then Return

        cache(framePath).Dispose()
        cache.Remove(framePath)
        activeProjectForm.stagedStamps.Remove(framePath)

        If activeProjectForm.frameTimes.ContainsKey(framePath) Then
            activeProjectForm.frameTimes(framePath) = File.GetLastWriteTime(framePath)
        End If
        activeProjectForm.UpdateInfoLabel()
    End Sub

    Public Shared Sub RefreshAfterEditor()
        If activeProjectForm IsNot Nothing AndAlso Not activeProjectForm.IsDisposed Then
            activeProjectForm.LoadItems()
        End If
    End Sub

    ' Form1's edits become a step in ProjectForm's own list history so they can
    ' be undone from there as well.
    Public Shared Sub RecordEditorChanges()
        If activeProjectForm Is Nothing OrElse activeProjectForm.IsDisposed Then Return

        activeProjectForm.showListHistory = True
        activeProjectForm.PushListHistory("Edit Frames")
    End Sub

    ' Undo/redo for the frame LIST itself (add, remove, paste, reorder). Image
    ' edits belong to Form1; list edits have their own history here.
    Private Class FrameSnapshot
        Public Property Image As Bitmap
        Public Property Path As String
    End Class

    Private Class FrameListState
        Implements IDisposable

        Public Property Frames As List(Of String)
        Public Property Snapshots As New List(Of FrameSnapshot)()
        Public Property SelectedIndex As Integer
        Public Property ActionName As String
        Public Property PasteSizeMode As PasteSizeMode = PasteSizeMode.NewSize
        Public Property PastePlacement As PastePlacement = PastePlacement.Center
        Public Property PastePaths As New List(Of String)()

        Public Sub Dispose() Implements IDisposable.Dispose
            For Each snap As FrameSnapshot In Snapshots
                If snap.Image IsNot Nothing Then snap.Image.Dispose()
            Next
            Snapshots.Clear()
        End Sub
    End Class

    Private listHistory As New List(Of FrameListState)()
    Private listHistoryIndex As Integer = -1

    ' Original pasted images, keyed by frame path, so paste size/placement can
    ' be rebuilt when the user steps back/forward in ProjectForm history.
    Private pasteSources As New Dictionary(Of String, Bitmap)()

    Private Sub ProjectForm_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        If Me.Owner Is Nothing OrElse Not TypeOf Me.Tag Is SpriteData Then
            Me.Close()
            Return
        End If
        If Not Object.ReferenceEquals(Me.Tag, Me.Owner.Tag) Then
            Me.Close()
            Return
        End If

        Me.Owner.Visible = False
        Me.KeyPreview = True
        activeProjectForm = Me

        ' Give the ListView the modern Explorer theme instead of the classic one.
        SetWindowTheme(ListView1.Handle, "Explorer", Nothing)

        LoadUI()
        LoadIcons()
        RestoreProjectSettings()
        AddHandler Application.Idle, AddressOf Application_Idle
    End Sub

    ' Clipboard has no change event, so keep the Paste button in sync while
    ' this form is open.
    Private Sub Application_Idle(sender As Object, e As EventArgs)
        Dim available As Boolean = False
        Try
            available = Clipboard.ContainsImage() OrElse Clipboard.ContainsData("PNG") OrElse
                        Clipboard.ContainsFileDropList()
        Catch
        End Try

        Dim state As String = If(available, "1", "0")
        If state = lastClipboardState Then Return
        lastClipboardState = state
        PasteToolStripButton.Enabled = available
    End Sub

    Private Sub RememberProjectSettings()
        Dim settings As New ProjectRememberedSettings()
        settings.WindowStateValue = Me.WindowState
        settings.ShowPreview = Chk_ShowPreview.Checked

        For Each ctl As Control In AllProjectControls(Me.Controls)
            If String.IsNullOrEmpty(ctl.Name) Then Continue For
            If TypeOf ctl Is CheckBox Then
                settings.CheckStates(ctl.Name) = DirectCast(ctl, CheckBox).Checked
            ElseIf TypeOf ctl Is RadioButton Then
                settings.RadioStates(ctl.Name) = DirectCast(ctl, RadioButton).Checked
            ElseIf TypeOf ctl Is NumericUpDown Then
                settings.Numerics(ctl.Name) = DirectCast(ctl, NumericUpDown).Value
            End If
        Next

        rememberedProjectSettings = settings
    End Sub

    Private Function AllProjectControls(controls As Control.ControlCollection) As List(Of Control)
        Dim result As New List(Of Control)()
        For Each ctl As Control In controls
            result.Add(ctl)
            If ctl.HasChildren Then result.AddRange(AllProjectControls(ctl.Controls))
        Next
        Return result
    End Function

    Private Sub RestoreProjectSettings()
        If rememberedProjectSettings Is Nothing Then Return

        If rememberedProjectSettings.WindowStateValue <> FormWindowState.Minimized Then
            Me.WindowState = rememberedProjectSettings.WindowStateValue
        End If
        Chk_ShowPreview.Checked = rememberedProjectSettings.ShowPreview

        For Each ctl As Control In AllProjectControls(Me.Controls)
            If TypeOf ctl Is CheckBox Then
                Dim state As Boolean = False
                If rememberedProjectSettings.CheckStates.TryGetValue(ctl.Name, state) Then
                    DirectCast(ctl, CheckBox).Checked = state
                End If
            ElseIf TypeOf ctl Is RadioButton Then
                Dim state As Boolean = False
                If rememberedProjectSettings.RadioStates.TryGetValue(ctl.Name, state) Then
                    DirectCast(ctl, RadioButton).Checked = state
                End If
            ElseIf TypeOf ctl Is NumericUpDown Then
                Dim value As Decimal = 0D
                If rememberedProjectSettings.Numerics.TryGetValue(ctl.Name, value) Then
                    DirectCast(ctl, NumericUpDown).Value = value
                End If
            End If
        Next
    End Sub

    Public Sub LoadUI()
        UpdateClipboardButtons()

        InitPreviewIcons()
        LoadItems()

        Dim currSpr As SpriteData = TryCast(Me.Tag, SpriteData)
        If originalFrames.Count = 0 AndAlso currSpr IsNot Nothing AndAlso currSpr.Frames IsNot Nothing Then
            originalFrames.AddRange(currSpr.Frames)
        End If

        If listHistory.Count = 0 Then
            PushListHistory("Open Frames")
        End If
        UpdateFrameNavButtons()
        UpdateHistoryButtons()
    End Sub

    Private Sub InitPreviewIcons()
        If frameIcons Is Nothing Then
            frameIcons = New ImageList()
            frameIcons.ImageSize = New Size(64, 64)
            frameIcons.ColorDepth = ColorDepth.Depth32Bit
            frameIcons.TransparentColor = Color.Transparent
        Else
            frameIcons.Images.Clear()
        End If

        ' Big thumbnails, one per frame, shown at full item size.
        ListView1.View = View.LargeIcon
        ListView1.LargeImageList = frameIcons
        ListView1.AllowDrop = True

        If animTimer Is Nothing Then
            ' Playback starts paused.
            animTimer = New Timer()
            animTimer.Interval = AnimationInterval()
            AddHandler animTimer.Tick, AddressOf AnimationTimer_Tick
        End If
    End Sub

    ' Returns a copy of the frame image, preferring staged in-memory changes.
    Private Function GetFrameImage(path As String) As Bitmap
        If String.IsNullOrEmpty(path) Then Return Nothing

        If frameImageCache.ContainsKey(path) Then
            Return DirectCast(frameImageCache(path).Clone(), Bitmap)
        End If

        Return ImagePreviewHelpers.LoadBitmapUnlocked(path)
    End Function

    Private Function FrameFileExists(path As String) As Boolean
        Return Not String.IsNullOrEmpty(path) AndAlso
               (frameImageCache.ContainsKey(path) OrElse File.Exists(path))
    End Function

    Private Sub StageFrame(path As String, image As Bitmap)
        If String.IsNullOrEmpty(path) OrElse image Is Nothing Then Return

        If frameImageCache.ContainsKey(path) Then frameImageCache(path).Dispose()
        frameImageCache(path) = DirectCast(image.Clone(), Bitmap)

        stagedVersionCounter += 1
        stagedStamps(path) = stagedVersionCounter
    End Sub

    Private Sub DisposeFrameCache()
        For Each image As Bitmap In frameImageCache.Values
            image.Dispose()
        Next
        frameImageCache.Clear()
        stagedStamps.Clear()
    End Sub

    ' Writes via a temporary file so a still-open handle on the target cannot
    ' cause a GDI+ error, and retries briefly for transient locks.
    Private Function SaveStagedBitmap(image As Bitmap, target As String) As Boolean
        If image Is Nothing OrElse String.IsNullOrEmpty(target) Then Return False

        Dim folder As String = Path.GetDirectoryName(target)
        If Not String.IsNullOrEmpty(folder) AndAlso Not Directory.Exists(folder) Then Directory.CreateDirectory(folder)

        Dim tempPath As String = Path.Combine(folder, "~sie_" & Guid.NewGuid().ToString("N") & ".png")
        Try
            image.Save(tempPath, ImageFormat.Png)

            For attempt As Integer = 1 To 10
                Try
                    File.Copy(tempPath, target, True)
                    Return True
                Catch ex As IOException
                    If attempt = 10 Then Throw
                    System.Threading.Thread.Sleep(50)
                Catch ex As UnauthorizedAccessException
                    If attempt = 10 Then Throw
                    System.Threading.Thread.Sleep(50)
                End Try
            Next
            Return False
        Catch ex As Exception
            MsgBox("Could not save frame """ & target & """: " & ex.Message,
                   MsgBoxStyle.Exclamation, "Save failed")
            Return False
        Finally
            Try
                If File.Exists(tempPath) Then File.Delete(tempPath)
            Catch
            End Try
        End Try
    End Function

    ' Confirm writes every staged image and the .sprite.gmx; nothing is
    ' written before this point. If a frame cannot be saved, its pixels stay
    ' in RAM and nothing is discarded.
    Private Sub CommitStagedChanges()
        Dim currSpr As SpriteData = TryCast(Me.Tag, SpriteData)
        Dim allSaved As Boolean = True

        For Each kvp As KeyValuePair(Of String, Bitmap) In frameImageCache
            If String.IsNullOrEmpty(kvp.Key) Then Continue For
            If Not SaveStagedBitmap(kvp.Value, kvp.Key) Then allSaved = False
        Next

        If Not allSaved Then Return

        If currSpr IsNot Nothing Then SaveFrameOrderToSpriteFile()
        DisposeFrameCache()
    End Sub

    ' Closing without Confirm restores the original frame list and discards
    ' every staged image, leaving files and the project file untouched.
    Private Sub DiscardStagedChanges()
        Dim currSpr As SpriteData = TryCast(Me.Tag, SpriteData)
        If currSpr IsNot Nothing AndAlso currSpr.Frames IsNot Nothing Then
            currSpr.Frames.Clear()
            currSpr.Frames.AddRange(originalFrames)
        End If
        framesReordered = False
        pendingCanvasSize = Nothing
        DisposeFrameCache()
    End Sub

    Private Sub LoadItems(Optional selectIndex As Integer = -1)
        DisposePreviewImage()
        ListView1.Items.Clear()
        frameTimes.Clear()

        ' Paths are reused when frames move, so cached thumbnails would show
        ' the previous frame's picture. Rebuild them from the current files.
        frameIcons.Images.Clear()

        Dim currSpr As SpriteData = TryCast(Me.Tag, SpriteData)
        If currSpr Is Nothing OrElse currSpr.Frames Is Nothing Then Exit Sub

        For frameNumber As Integer = 0 To currSpr.Frames.Count - 1
            Dim fr As String = currSpr.Frames(frameNumber)
            If FrameFileExists(fr) Then
                If File.Exists(fr) Then frameTimes(fr) = File.GetLastWriteTime(fr)

                ' Show the frame's position, not the raw file name.
                Dim lvi As New ListViewItem((frameNumber + 1).ToString())

                With lvi
                    .Tag = fr
                End With

                Dim frameImage As Bitmap = GetFrameImage(fr)
                If frameImage IsNot Nothing Then
                    Dim key As String = "frame:" & fr
                    Dim thumb As Bitmap = ImagePreviewHelpers.CreateThumbnail(frameImage, frameIcons.ImageSize.Width)
                    frameImage.Dispose()

                    If frameIcons.Images.ContainsKey(key) Then
                        thumb.Dispose()
                    Else
                        frameIcons.Images.Add(key, thumb)
                    End If

                    lvi.ImageKey = key
                End If

                ListView1.Items.Add(lvi)
            End If
        Next

        UpdateFramePreview()

        If selectIndex >= 0 AndAlso selectIndex < ListView1.Items.Count Then
            programmaticSelection = True
            ListView1.Items(selectIndex).Selected = True
            ListView1.Items(selectIndex).Focused = True
            ListView1.EnsureVisible(selectIndex)
            programmaticSelection = False
        End If

        UpdateFrameNavButtons()
        UpdateInfoLabel()
    End Sub

    Private Sub DisposePreviewImage()
        Dim oldImage As Image = PictureBox1.Image
        If oldImage IsNot Nothing Then
            PictureBox1.Image = Nothing
            oldImage.Dispose()
        End If
    End Sub

    Private Function AnimationInterval() As Integer
        Dim fps As Integer = CInt(NumericUpDown1.Value)
        If fps < 1 Then fps = 1
        Return Math.Max(1, CInt(1000 / fps))
    End Function

    Private Sub Button1_Click(sender As Object, e As EventArgs) Handles Button1.Click
        If animTimer Is Nothing Then Return
        animTimer.Enabled = Not animTimer.Enabled
    End Sub

    Private Sub NumericUpDown1_ValueChanged(sender As Object, e As EventArgs) Handles NumericUpDown1.ValueChanged
        If animTimer IsNot Nothing Then animTimer.Interval = AnimationInterval()
    End Sub

    Private Sub AnimationTimer_Tick(sender As Object, e As EventArgs)
        Dim currSpr As SpriteData = TryCast(Me.Tag, SpriteData)
        If currSpr Is Nothing OrElse currSpr.Frames Is Nothing OrElse currSpr.Frames.Count = 0 Then
            animTimer.Stop()
            Return
        End If

        ' Playback is preview-only: ListView selection is never touched.
        previewFrameIndex = (previewFrameIndex + 1 + currSpr.Frames.Count) Mod currSpr.Frames.Count
        RenderPreviewFrame()
    End Sub

    Private Sub ProjectForm_Resize(sender As Object, e As EventArgs) Handles Me.Resize
        ' Rebuild the checkerboard at the new picture-box size.
        RenderPreviewFrame()
    End Sub

    Private Sub UpdateInfoLabel()
        If StatusStrip1 Is Nothing Then Return
        If infoLabel Is Nothing Then
            infoLabel = New ToolStripStatusLabel()
            StatusStrip1.Items.Add(infoLabel)
        End If

        Dim currSpr As SpriteData = TryCast(Me.Tag, SpriteData)
        Dim frameCount As Integer = If(currSpr IsNot Nothing AndAlso currSpr.Frames IsNot Nothing, currSpr.Frames.Count, 0)

        ' Read the size from the image that is actually being displayed, so
        ' crop / undo-crop / add are reflected immediately.
        Dim resolution As Size = Size.Empty
        If frameCount > 0 Then
            Dim firstImage As Bitmap = GetFrameImage(currSpr.Frames(0))
            If firstImage IsNot Nothing Then
                resolution = firstImage.Size
                firstImage.Dispose()
            End If
        End If
        If resolution.IsEmpty Then
            resolution = GetCurrentCanvasSize()
        End If

        ' Every frame is held as a 32-bpp bitmap, staged in RAM or loaded on
        ' demand from disk. All frames share one resolution.
        Dim bytes As Long = CLng(resolution.Width) * CLng(resolution.Height) * 4L * CLng(frameCount)

        Dim memoryText As String
        If bytes < 1048576L Then
            memoryText = (bytes / 1024.0).ToString("F1") & " KB"
        Else
            memoryText = (bytes / 1048576.0).ToString("F2") & " MB"
        End If

        infoLabel.Text = "Resolution: " & resolution.Width.ToString() & " x " & resolution.Height.ToString() &
                         "    Frames: " & frameCount.ToString() &
                         "    RAM: " & memoryText
    End Sub

    Private Sub UpdateFrameNavButtons()
        Dim hasSelection As Boolean = (ListView1.SelectedItems.Count > 0 AndAlso ListView1.Items.Count > 1)
        SecondFrameToolStripButton.Enabled = hasSelection
        NextFrameToolStripButton.Enabled = hasSelection
    End Sub

    Private Sub UpdateClipboardButtons()
        Dim hasSelection As Boolean = (ListView1.SelectedItems.Count > 0)
        CopyToolStripButton.Enabled = hasSelection
        CutToolStripButton.Enabled = hasSelection
        SaveFrameToolStripButton.Enabled = hasSelection
        Try
            PasteToolStripButton.Enabled = Clipboard.ContainsImage() OrElse Clipboard.ContainsData("PNG")
        Catch
            PasteToolStripButton.Enabled = False
        End Try
    End Sub

    Public Sub LoadIcons()
        ConfirmToolStripButton.Image = StockIcons.GetIconFromLib("shell32.dll", 300)

        SecondFrameToolStripButton.Image = StockIcons.GetIconFromLib("imageres.dll", 284)
        NextFrameToolStripButton.Image = StockIcons.GetIconFromLib("imageres.dll", 285)

        NewToolStripButton.Image = StockIcons.GetIconFromLib("shell32.dll", 0)
        OpenToolStripButton.Image = StockIcons.GetIconFromLib("shell32.dll", 266)
        AddImageToolStripButton.Image = StockIcons.GetIconFromLib("shell32.dll", 205)
        SaveToolStripButton.Image = StockIcons.GetIconFromLib("shell32.dll", 258)
        SaveFrameToolStripButton.Image = StockIcons.GetIconFromLib("shell32.dll", 258)

        BackToolStripSplitButton.Image = StockIcons.GetIconFromLib("shell32.dll", 295, flipHorizontal:=False)
        FowardToolStripSplitButton.Image = StockIcons.GetIconFromLib("shell32.dll", 295, flipHorizontal:=True)

        CutToolStripButton.Image = StockIcons.GetIconFromLib("shell32.dll", 259)
        CopyToolStripButton.Image = StockIcons.GetIconFromLib("shell32.dll", 134)
        PasteToolStripButton.Image = StockIcons.GetIconFromLib("shell32.dll", 260)

        InsertToolStripButton.Image = StockIcons.GetIconFromLib("imageres.dll", 280)
        AddToolStripButton.Image = StockIcons.GetIconFromLib("imageres.dll", 288)

        EditToolStripButton.Image = StockIcons.GetIconFromLib("imageres.dll", 247)
        ShowPreviewToolStripButton.Image = StockIcons.GetIconFromLib("imageres.dll", 251)

    End Sub

    Private Sub CheckBox1_CheckedChanged(sender As Object, e As EventArgs) Handles Chk_ShowPreview.CheckedChanged
        P_Preview.Visible = Chk_ShowPreview.Checked
        If Chk_ShowPreview.Checked Then UpdateFramePreview()
    End Sub

    Private Sub ConfirmToolStripButton_Click(sender As Object, e As EventArgs) Handles ConfirmToolStripButton.Click
        confirmedClose = True
        CommitStagedChanges()
        Me.Close()
    End Sub

    Private Function HasPendingChanges() As Boolean
        Return frameImageCache.Count > 0 OrElse framesReordered
    End Function

    Private Sub ProjectForm_FormClosing(sender As Object, e As FormClosingEventArgs) Handles Me.FormClosing
        RemoveHandler Application.Idle, AddressOf Application_Idle
        RememberProjectSettings()

        If animTimer IsNot Nothing Then
            animTimer.Stop()
            animTimer.Dispose()
            animTimer = Nothing
        End If

        DisposePreviewImage()

        If Not confirmedClose Then
            If HasPendingChanges() Then
                Dim result As DialogResult = MessageBox.Show(
                    "You have unsaved changes. Do you want to save the frames?",
                    "Unsaved Changes", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning)

                If result = DialogResult.Cancel Then
                    e.Cancel = True
                    Return
                End If

                If result = DialogResult.Yes Then
                    confirmedClose = True
                    CommitStagedChanges()
                Else
                    DiscardStagedChanges()
                End If
            Else
                DiscardStagedChanges()
            End If
        End If

        Form1.ClearFrameHistoryStore()

        For Each pasted As Bitmap In pasteSources.Values
            pasted.Dispose()
        Next
        pasteSources.Clear()

        For Each state As FrameListState In listHistory
            state.Dispose()
        Next
        listHistory.Clear()

        If activeProjectForm Is Me Then activeProjectForm = Nothing

        If Me.Owner IsNot Nothing Then Me.Owner.Visible = True
    End Sub

    ' Reload thumbnails/preview after Form1 saved one of the frame files.
    Private Sub ProjectForm_Activated(sender As Object, e As EventArgs) Handles Me.Activated
        RefreshIfFramesChanged()
    End Sub

    Private Sub RefreshIfFramesChanged()
        Dim changed As Boolean = False

        For Each kvp As KeyValuePair(Of String, DateTime) In frameTimes
            If File.Exists(kvp.Key) AndAlso File.GetLastWriteTime(kvp.Key) <> kvp.Value Then
                changed = True
                Exit For
            End If
        Next

        If changed Then LoadItems()
    End Sub

    Private Sub ListView1_ItemActivate(sender As Object, e As EventArgs) Handles ListView1.ItemActivate
        OpenSelectedFrameInEditor()
    End Sub

    Private Sub EditToolStripButton_Click(sender As Object, e As EventArgs) Handles EditToolStripButton.Click
        OpenSelectedFrameInEditor()
    End Sub

    Private Sub OpenSelectedFrameInEditor()
        If ListView1.SelectedItems.Count = 0 Then Return

        Dim framePath As String = TryCast(ListView1.SelectedItems(0).Tag, String)
        If Not FrameFileExists(framePath) Then Return

        ' Form1 reads staged frames from this form's memory and writes edits
        ' back there, so no file is touched until Confirm.
        Dim editorForm As New Form1 With {
            .Owner = Me,
            .CurrentLoadedImage = framePath,
            .CurrentLoadedSprite = TryCast(Me.Tag, SpriteData)
        }

        AddHandler editorForm.FormClosed,
            Sub(s, args)
                If Not Me.IsDisposed Then
                    LoadItems()
                    UpdateFramePreview()
                End If
            End Sub

        editorForm.ShowDialog(Me)
    End Sub

    Private Sub ListView1_ItemSelectionChanged(sender As Object, e As ListViewItemSelectionChangedEventArgs) Handles ListView1.ItemSelectionChanged
        If Not programmaticSelection Then showListHistory = False
        SaveFrameToolStripButton.Enabled = ListView1.SelectedItems.Count = 0
        UpdateFrameNavButtons()
        UpdateFramePreview()
        UpdateHistoryButtons()
        UpdateClipboardButtons()
    End Sub

    ' Full-size preview of the selected frame. The image is loaded through a
    ' stream so the file is not locked when Form1 saves back over it.
    Private Sub UpdateFramePreview()
        If ListView1.SelectedItems.Count > 0 Then
            previewFrameIndex = ListView1.SelectedItems(0).Index
        End If
        RenderPreviewFrame()
    End Sub

    Private Sub RenderPreviewFrame()
        Dim currSpr As SpriteData = TryCast(Me.Tag, SpriteData)
        Dim framePath As String = Nothing

        If currSpr IsNot Nothing AndAlso currSpr.Frames IsNot Nothing AndAlso
           previewFrameIndex >= 0 AndAlso previewFrameIndex < currSpr.Frames.Count Then
            framePath = currSpr.Frames(previewFrameIndex)
        ElseIf ListView1.SelectedItems.Count > 0 Then
            framePath = TryCast(ListView1.SelectedItems(0).Tag, String)
        End If

        Dim color1 As Color = Color.LightGray
        Dim color2 As Color = Color.White
        Dim squareSize As Integer = 16
        ImagePreviewHelpers.GetCheckerSettings(color1, color2, squareSize)

        Dim width As Integer = Math.Max(1, PictureBox1.ClientSize.Width)
        Dim height As Integer = Math.Max(1, PictureBox1.ClientSize.Height)

        Dim frameImage As Bitmap = GetFrameImage(framePath)
        Try
            Dim preview As Bitmap = ImagePreviewHelpers.CreatePreviewImage(frameImage, width, height, color1, color2, squareSize)
            Dim oldImage As Image = PictureBox1.Image
            PictureBox1.Image = preview
            If oldImage IsNot Nothing Then oldImage.Dispose()
        Finally
            If frameImage IsNot Nothing Then frameImage.Dispose()
        End Try
    End Sub

    Private Sub SecondFrameToolStripButton_Click(sender As Object, e As EventArgs) Handles SecondFrameToolStripButton.Click
        MoveFrameSelection(-1)
    End Sub

    Private Sub NextFrameToolStripButton_Click(sender As Object, e As EventArgs) Handles NextFrameToolStripButton.Click
        MoveFrameSelection(1)
    End Sub

    ' Next/Previous move the selected frame one step. At an end they wrap to
    ' the other end, so the buttons are never disabled. Files are renumbered
    ' afterwards to match the new order (sprite3_1, _2, _3...).
    Private Sub MoveFrameSelection(direction As Integer)
        Dim currSpr As SpriteData = TryCast(Me.Tag, SpriteData)
        If currSpr Is Nothing OrElse currSpr.Frames Is Nothing OrElse currSpr.Frames.Count = 0 Then Return

        If ListView1.SelectedItems.Count = 0 Then
            Dim first As Integer = If(direction > 0, 0, currSpr.Frames.Count - 1)
            ListView1.Items(first).Selected = True
            ListView1.Items(first).Focused = True
            ListView1.EnsureVisible(first)
            UpdateFramePreview()
            UpdateHistoryButtons()
            Return
        End If

        Dim index As Integer = ListView1.SelectedItems(0).Index
        Dim count As Integer = currSpr.Frames.Count
        Dim target As Integer = (index + direction + count) Mod count
        If target = index Then Return

        Dim movedPath As String = currSpr.Frames(index)
        currSpr.Frames.RemoveAt(index)
        currSpr.Frames.Insert(target, movedPath)

        showListHistory = True
        ApplySequentialFrameNames(target)
        PushListHistory(If(direction > 0, "Move Frame Forward", "Move Frame Backward"))
    End Sub

    Private Function GetSpriteBaseName(spritePath As String) As String
        Dim name As String = Path.GetFileNameWithoutExtension(spritePath)
        If name.EndsWith(".sprite", StringComparison.OrdinalIgnoreCase) Then
            name = name.Substring(0, name.Length - ".sprite".Length)
        End If
        Return name
    End Function

    ' Renumbers frame names to 1..N in memory only. Nothing is written until
    ' Confirm; the staged images and histories simply move to the new paths.
    Private Sub ApplySequentialFrameNames(Optional selectIndex As Integer = -1,
                                          Optional pushHistory As Boolean = True)
        Dim currSpr As SpriteData = TryCast(Me.Tag, SpriteData)
        If currSpr Is Nothing OrElse currSpr.Frames Is Nothing Then Return
        If String.IsNullOrEmpty(currSpr.Path) Then Return

        Dim imagesFolder As String = Path.Combine(Path.GetDirectoryName(currSpr.Path), "images")
        Dim baseName As String = GetSpriteBaseName(currSpr.Path)
        Dim mapping As New Dictionary(Of String, String)()
        Dim oldPaths As New List(Of String)(currSpr.Frames)

        ' Snapshot every staged image FIRST. Re-keying one path at a time
        ' collapsed frames when e.g. _3 had to move to _1 and _1 to _2.
        Dim stagedImages As New List(Of Bitmap)()
        For Each oldPath As String In currSpr.Frames
            Dim img As Bitmap = Nothing
            If frameImageCache.ContainsKey(oldPath) Then
                img = DirectCast(frameImageCache(oldPath).Clone(), Bitmap)
            Else
                img = ImagePreviewHelpers.LoadBitmapUnlocked(oldPath)
            End If
            If img Is Nothing Then img = New Bitmap(1, 1)
            stagedImages.Add(img)
        Next

        Dim pastedImages As New List(Of Bitmap)()
        Dim pastedKeys As New List(Of String)()
        For Each oldPath As String In currSpr.Frames
            If pasteSources.ContainsKey(oldPath) Then
                pastedImages.Add(DirectCast(pasteSources(oldPath).Clone(), Bitmap))
                pastedKeys.Add(oldPath)
            End If
        Next

        Dim oldStamps As New Dictionary(Of String, Long)(stagedStamps)

        DisposeFrameCache()
        For Each pasted As Bitmap In pasteSources.Values
            pasted.Dispose()
        Next
        pasteSources.Clear()

        currSpr.Frames.Clear()

        For i As Integer = 0 To stagedImages.Count - 1
            Dim oldPath As String = oldPaths(i)
            Dim newPath As String = Path.Combine(imagesFolder, baseName & "_" & (i + 1).ToString() & ".png")

            frameImageCache(newPath) = stagedImages(i)
            If oldStamps.ContainsKey(oldPath) Then stagedStamps(newPath) = oldStamps(oldPath)
            currSpr.Frames.Add(newPath)

            If Not String.Equals(oldPath, newPath, StringComparison.OrdinalIgnoreCase) Then
                mapping(oldPath) = newPath
            End If
        Next

        For i As Integer = 0 To pastedKeys.Count - 1
            Dim newKey As String = Nothing
            If mapping.TryGetValue(pastedKeys(i), newKey) Then
                pasteSources(newKey) = pastedImages(i)
            Else
                pasteSources(pastedKeys(i)) = pastedImages(i)
            End If
        Next

        If mapping.Count > 0 Then
            Form1.RekeyFrameHistories(mapping)

            Dim newTimes As New Dictionary(Of String, DateTime)()
            For Each kvp As KeyValuePair(Of String, DateTime) In frameTimes
                Dim key As String = kvp.Key
                If mapping.ContainsKey(key) Then key = mapping(key)
                newTimes(key) = kvp.Value
            Next
            frameTimes.Clear()
            For Each kvp As KeyValuePair(Of String, DateTime) In newTimes
                frameTimes(kvp.Key) = kvp.Value
            Next

            For Each st As FrameListState In listHistory
                If st.Frames IsNot Nothing Then
                    For i As Integer = 0 To st.Frames.Count - 1
                        If mapping.ContainsKey(st.Frames(i)) Then st.Frames(i) = mapping(st.Frames(i))
                    Next
                End If
                For i As Integer = 0 To st.PastePaths.Count - 1
                    If mapping.ContainsKey(st.PastePaths(i)) Then st.PastePaths(i) = mapping(st.PastePaths(i))
                Next
            Next
        End If

        framesReordered = True
        LoadItems(selectIndex)
        If pushHistory Then PushListHistory("Renumber Frames")
    End Sub

    ' Drag a frame onto another one to change its order in the animation.
    Private Sub ListView1_ItemDrag(sender As Object, e As ItemDragEventArgs) Handles ListView1.ItemDrag
        ListView1.DoDragDrop(e.Item, DragDropEffects.Move)
    End Sub

    Private Sub ListView1_DragOver(sender As Object, e As DragEventArgs) Handles ListView1.DragOver
        e.Effect = DragDropEffects.Move
    End Sub

    Private Sub ListView1_DragDrop(sender As Object, e As DragEventArgs) Handles ListView1.DragDrop
        If Not e.Data.GetDataPresent(GetType(ListViewItem)) Then Return

        Dim draggedItem As ListViewItem = DirectCast(e.Data.GetData(GetType(ListViewItem)), ListViewItem)
        Dim clientPoint As Point = ListView1.PointToClient(New Point(e.X, e.Y))
        Dim targetItem As ListViewItem = ListView1.GetItemAt(clientPoint.X, clientPoint.Y)

        If draggedItem Is Nothing OrElse targetItem Is Nothing OrElse draggedItem Is targetItem Then Return

        Dim fromIndex As Integer = draggedItem.Index
        Dim toIndex As Integer = targetItem.Index

        ListView1.Items.RemoveAt(fromIndex)
        If fromIndex < toIndex Then toIndex -= 1
        ListView1.Items.Insert(toIndex, draggedItem)

        framesReordered = True
        RebuildFramesFromList()
        showListHistory = True
        ApplySequentialFrameNames(toIndex, False)
        PushListHistory("Reorder Frames")
    End Sub

    Private Sub RebuildFramesFromList()
        Dim currSpr As SpriteData = TryCast(Me.Tag, SpriteData)
        If currSpr Is Nothing Then Return

        currSpr.Frames.Clear()
        For Each item As ListViewItem In ListView1.Items
            Dim path As String = TryCast(item.Tag, String)
            If Not String.IsNullOrEmpty(path) Then currSpr.Frames.Add(path)
        Next

        UpdateFramePreview()
    End Sub

    ' Writes only the <frames> section back to the .sprite.gmx file so origins,
    ' bounding box and all other sprite settings stay exactly as they were.
    Private Sub SaveFrameOrderToSpriteFile()
        If Not framesReordered Then Return

        Dim currSpr As SpriteData = TryCast(Me.Tag, SpriteData)
        If currSpr Is Nothing OrElse String.IsNullOrEmpty(currSpr.Path) OrElse Not File.Exists(currSpr.Path) Then Return

        Try
            Dim doc As XDocument = XDocument.Load(currSpr.Path, LoadOptions.PreserveWhitespace)
            Dim framesElement As XElement = doc.Descendants("frames").FirstOrDefault()
            If framesElement Is Nothing Then Return

            framesElement.RemoveNodes()

            If pendingCanvasSize.HasValue Then
                Dim widthElement As XElement = doc.Descendants("width").FirstOrDefault()
                Dim heightElement As XElement = doc.Descendants("height").FirstOrDefault()

                If widthElement IsNot Nothing AndAlso heightElement IsNot Nothing Then
                    widthElement.Value = pendingCanvasSize.Value.Width.ToString()
                    heightElement.Value = pendingCanvasSize.Value.Height.ToString()
                End If
            End If

            Dim spriteDir As String = Path.GetDirectoryName(currSpr.Path)
            For i As Integer = 0 To currSpr.Frames.Count - 1
                Dim relativePath As String = GetRelativePath(spriteDir, currSpr.Frames(i))
                framesElement.Add(New XElement("frame", relativePath,
                                               New XAttribute("index", i.ToString())))
            Next

            doc.Save(currSpr.Path)
            framesReordered = False
            pendingCanvasSize = Nothing
        Catch ex As Exception
            MsgBox("Could not save frame order to """ & currSpr.Path & """: " & ex.Message,
                   MsgBoxStyle.Exclamation, "Save failed")
        End Try
    End Sub

    Private Function GetRelativePath(baseDir As String, fullPath As String) As String
        Try
            Dim baseUri As New Uri(TrimEndSeparator(baseDir) & Path.DirectorySeparatorChar)
            Dim fileUri As New Uri(fullPath)
            Dim relative As String = baseUri.MakeRelativeUri(fileUri).ToString()
            Return Uri.UnescapeDataString(relative.Replace("/"c, "\"c))
        Catch
            Return Path.GetFileName(fullPath)
        End Try
    End Function

    Private Function TrimEndSeparator(folder As String) As String
        If String.IsNullOrEmpty(folder) Then Return folder
        Return folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
    End Function

    Private Sub PushListHistory(actionName As String,
                                Optional sizeMode As PasteSizeMode = PasteSizeMode.NewSize,
                                Optional placement As PastePlacement = PastePlacement.Center,
                                Optional pastePaths As List(Of String) = Nothing)
        For i As Integer = listHistory.Count - 1 To listHistoryIndex + 1 Step -1
            listHistory(i).Dispose()
            listHistory.RemoveAt(i)
        Next

        Dim currSpr As SpriteData = TryCast(Me.Tag, SpriteData)
        Dim state As New FrameListState()
        state.ActionName = actionName
        state.PasteSizeMode = sizeMode
        state.PastePlacement = placement
        If pastePaths IsNot Nothing Then state.PastePaths.AddRange(pastePaths)
        state.SelectedIndex = If(ListView1.SelectedItems.Count > 0, ListView1.SelectedItems(0).Index, -1)
        state.Frames = New List(Of String)()
        If currSpr IsNot Nothing AndAlso currSpr.Frames IsNot Nothing Then
            state.Frames.AddRange(currSpr.Frames)

            ' Store the actual pixels, not just paths. Renumbering files makes
            ' old paths point at different frames, which used to corrupt undo.
            For Each path As String In currSpr.Frames
                Dim snap As New FrameSnapshot()
                snap.Path = path
                snap.Image = GetFrameImage(path)
                state.Snapshots.Add(snap)
            Next
        End If

        listHistory.Add(state)
        listHistoryIndex = listHistory.Count - 1
        UpdateHistoryButtons()
    End Sub

    Private Sub RestoreListHistory(index As Integer)
        If index < 0 OrElse index >= listHistory.Count OrElse index = listHistoryIndex Then Return

        Dim state As FrameListState = listHistory(index)
        Dim currSpr As SpriteData = TryCast(Me.Tag, SpriteData)
        If currSpr Is Nothing Then Return

        If String.IsNullOrEmpty(currSpr.Path) Then Return

        Dim imagesFolder As String = Path.Combine(Path.GetDirectoryName(currSpr.Path), "images")
        Dim baseName As String = GetSpriteBaseName(currSpr.Path)

        ' Rebuild frames from the stored pixels in memory only. Relying on old
        ' paths replaced frames with whatever had since been renamed there.
        DisposeFrameCache()
        currSpr.Frames.Clear()
        frameTimes.Clear()

        For i As Integer = 0 To state.Snapshots.Count - 1
            Dim target As String = Path.Combine(imagesFolder, baseName & "_" & (i + 1).ToString() & ".png")
            Dim snap As FrameSnapshot = state.Snapshots(i)

            If snap.Image IsNot Nothing Then
                StageFrame(target, snap.Image)
            ElseIf Not String.IsNullOrEmpty(snap.Path) AndAlso File.Exists(snap.Path) Then
                Dim fallback As Bitmap = ImagePreviewHelpers.LoadBitmapUnlocked(snap.Path)
                If fallback IsNot Nothing Then
                    StageFrame(target, fallback)
                    fallback.Dispose()
                End If
            End If

            currSpr.Frames.Add(target)
            If File.Exists(target) Then frameTimes(target) = File.GetLastWriteTime(target)
        Next

        listHistoryIndex = index
        framesReordered = True
        LoadItems(state.SelectedIndex)

        For Each pasted As Bitmap In pasteSources.Values
            pasted.Dispose()
        Next
        pasteSources.Clear()

        UpdateHistoryButtons()
        UpdateClipboardButtons()
    End Sub

    ' With a frame selected the arrows work on that frame's image history;
    ' with no selection they work on the frame LIST history (add/remove/reorder).
    Private Function ShouldUseListHistory() As Boolean
        ' A newly added frame has no image history yet: keep the list history
        ' active so the add/paste can still be undone while it is selected.
        Return showListHistory OrElse ListView1.SelectedItems.Count = 0 OrElse
               Not Form1.HasFrameHistory(SelectedFramePath())
    End Function

    Private Sub UpdateHistoryButtons()
        If ShouldUseListHistory() Then
            UpdateListHistoryButtons()
        Else
            UpdateFrameHistoryButtons()
        End If
    End Sub

    Private Function SelectedFramePath() As String
        If ListView1.SelectedItems.Count = 0 Then Return Nothing
        Return TryCast(ListView1.SelectedItems(0).Tag, String)
    End Function

    Private Sub UpdateFrameHistoryButtons()
        Dim path As String = SelectedFramePath()
        Dim index As Integer = -1
        Dim count As Integer = 0
        Dim actions As List(Of String) = Form1.GetFrameHistory(path, index, count)
        Dim targetPath As String = path

        BackToolStripSplitButton.Enabled = index > 0
        FowardToolStripSplitButton.Enabled = index >= 0 AndAlso index < count - 1

        BackToolStripSplitButton.DropDownItems.Clear()
        For i As Integer = index To 1 Step -1
            Dim idx As Integer = i - 1
            Dim thumb As Bitmap = Form1.GetFrameHistoryThumbnail(targetPath, i)
            BackToolStripSplitButton.DropDownItems.Add(
                New ToolStripMenuItem(actions(i), thumb,
                                      Sub(s, e)
                                          Form1.JumpFrameHistoryIndex(targetPath, idx)
                                          UpdateFramePreview()
                                          UpdateHistoryButtons()
                                      End Sub))
        Next
        If index > 0 Then
            BackToolStripSplitButton.DropDownItems.Add(New ToolStripSeparator())
            BackToolStripSplitButton.DropDownItems.Add(
                New ToolStripMenuItem("Clear Frame History", Nothing,
                                      Sub(s, e)
                                          Form1.ClearFrameHistoryFor(targetPath)
                                          UpdateHistoryButtons()
                                      End Sub))
        End If

        FowardToolStripSplitButton.DropDownItems.Clear()
        For i As Integer = index + 1 To count - 1
            Dim idx As Integer = i
            Dim thumb As Bitmap = Form1.GetFrameHistoryThumbnail(targetPath, i)
            FowardToolStripSplitButton.DropDownItems.Add(
                New ToolStripMenuItem(actions(i), thumb,
                                      Sub(s, e)
                                          Form1.JumpFrameHistoryIndex(targetPath, idx)
                                          UpdateFramePreview()
                                          UpdateHistoryButtons()
                                      End Sub))
        Next
    End Sub

    Private Sub UpdateListHistoryButtons()
        BackToolStripSplitButton.Enabled = listHistoryIndex > 0
        FowardToolStripSplitButton.Enabled = listHistoryIndex < listHistory.Count - 1

        BackToolStripSplitButton.DropDownItems.Clear()
        For i As Integer = listHistoryIndex To 1 Step -1
            Dim idx As Integer = i - 1
            BackToolStripSplitButton.DropDownItems.Add(
                New ToolStripMenuItem(listHistory(i).ActionName, Nothing,
                                      Sub(s, e) RestoreListHistory(idx)))
        Next
        If listHistory.Count > 1 AndAlso listHistoryIndex > 0 Then
            BackToolStripSplitButton.DropDownItems.Add(New ToolStripSeparator())
            BackToolStripSplitButton.DropDownItems.Add(
                New ToolStripMenuItem("Clear List History", Nothing, Sub(s, e) ClearListHistory()))
        End If

        FowardToolStripSplitButton.DropDownItems.Clear()
        For i As Integer = listHistoryIndex + 1 To listHistory.Count - 1
            Dim idx As Integer = i
            FowardToolStripSplitButton.DropDownItems.Add(
                New ToolStripMenuItem(listHistory(i).ActionName, Nothing,
                                      Sub(s, e) RestoreListHistory(idx)))
        Next
    End Sub

    Private Sub ClearListHistory()
        If listHistory.Count = 0 Then Return

        Dim current As FrameListState = listHistory(listHistoryIndex)
        For i As Integer = listHistory.Count - 1 To 0 Step -1
            If listHistory(i) IsNot current Then
                listHistory(i).Dispose()
                listHistory.RemoveAt(i)
            End If
        Next
        listHistory.Clear()
        listHistory.Add(current)
        listHistoryIndex = 0
        UpdateHistoryButtons()
    End Sub

    Private Sub RemoveSelectedFrame()
        If ListView1.SelectedItems.Count = 0 Then Return

        Dim currSpr As SpriteData = TryCast(Me.Tag, SpriteData)
        If currSpr Is Nothing OrElse currSpr.Frames Is Nothing Then Return

        Dim firstIndex As Integer = ListView1.SelectedItems(0).Index
        Dim paths As New List(Of String)()
        For Each item As ListViewItem In ListView1.SelectedItems
            Dim path As String = TryCast(item.Tag, String)
            If Not String.IsNullOrEmpty(path) Then paths.Add(path)
        Next
        If paths.Count = 0 Then Return

        For Each path As String In paths
            currSpr.Frames.Remove(path)
            If frameImageCache.ContainsKey(path) Then
                frameImageCache(path).Dispose()
                frameImageCache.Remove(path)
                stagedStamps.Remove(path)
            End If
            If pasteSources.ContainsKey(path) Then
                pasteSources(path).Dispose()
                pasteSources.Remove(path)
            End If
        Next

        framesReordered = True
        showListHistory = True
        LoadItems(Math.Min(firstIndex, currSpr.Frames.Count - 1))
        PushListHistory(If(paths.Count > 1, "Removed Multiple Frames", "Remove Frame"))
    End Sub

    ' The resolution all frames must share: pending changes first, then the
    ' image actually on screen, and only then the value in the .sprite.gmx.
    Private Function GetCurrentCanvasSize() As Size
        If pendingCanvasSize.HasValue Then Return pendingCanvasSize.Value

        Dim currSpr As SpriteData = TryCast(Me.Tag, SpriteData)
        If currSpr IsNot Nothing AndAlso currSpr.Frames IsNot Nothing AndAlso currSpr.Frames.Count > 0 Then
            Dim firstImage As Bitmap = GetFrameImage(currSpr.Frames(0))
            If firstImage IsNot Nothing Then
                Dim size As Size = firstImage.Size
                firstImage.Dispose()
                If size.Width > 0 AndAlso size.Height > 0 Then Return size
            End If
        End If

        Return GetSpriteCanvasSize()
    End Function

    ' Resolution stored in the .sprite.gmx; falls back to an existing frame.
    Private Function GetSpriteCanvasSize() As Size
        Dim currSpr As SpriteData = TryCast(Me.Tag, SpriteData)

        If currSpr IsNot Nothing AndAlso Not String.IsNullOrEmpty(currSpr.Path) AndAlso File.Exists(currSpr.Path) Then
            Try
                Dim doc As XDocument = XDocument.Load(currSpr.Path)
                Dim widthElement As XElement = doc.Descendants("width").FirstOrDefault()
                Dim heightElement As XElement = doc.Descendants("height").FirstOrDefault()

                If widthElement IsNot Nothing AndAlso heightElement IsNot Nothing Then
                    Dim width As Integer = 0
                    Dim height As Integer = 0
                    If Integer.TryParse(widthElement.Value, width) AndAlso Integer.TryParse(heightElement.Value, height) AndAlso width > 0 AndAlso height > 0 Then
                        Return New Size(width, height)
                    End If
                End If
            Catch
            End Try
        End If

        If currSpr IsNot Nothing AndAlso currSpr.Frames IsNot Nothing AndAlso currSpr.Frames.Count > 0 Then
            Dim firstFrame As Bitmap = GetFrameImage(currSpr.Frames(0))
            If firstFrame IsNot Nothing Then
                Dim size As Size = firstFrame.Size
                firstFrame.Dispose()
                If size.Width > 0 AndAlso size.Height > 0 Then Return size
            End If
        End If

        Return New Size(32, 32)
    End Function

    Private Function BuildPastedBitmap(source As Image, original As Size,
                                       sizeMode As PasteSizeMode, placement As PastePlacement) As Bitmap
        Dim canvasSize As Size = original
        If sizeMode = PasteSizeMode.NewSize Then
            canvasSize = New Size(source.Width, source.Height)
        ElseIf sizeMode = PasteSizeMode.Maximal Then
            canvasSize = New Size(Math.Max(original.Width, source.Width), Math.Max(original.Height, source.Height))
        End If

        Dim bmp As New Bitmap(canvasSize.Width, canvasSize.Height)
        Using g As Graphics = Graphics.FromImage(bmp)
            g.Clear(Color.Transparent) ' pure ARGB(0,0,0,0) where nothing is pasted
            g.InterpolationMode = InterpolationMode.NearestNeighbor
            g.PixelOffsetMode = PixelOffsetMode.Half

            If placement = PastePlacement.Stretch Then
                g.DrawImage(source, 0, 0, canvasSize.Width, canvasSize.Height)
            Else
                Dim x As Integer = 0
                Dim y As Integer = 0
                If placement = PastePlacement.Center Then
                    x = (canvasSize.Width - source.Width) \ 2
                    y = (canvasSize.Height - source.Height) \ 2
                End If
                g.DrawImage(source, x, y, source.Width, source.Height)
            End If
        End Using
        Return bmp
    End Function

    Private Function ResizeFrameTo(image As Image, target As Size, placement As PastePlacement) As Bitmap
        Dim bmp As New Bitmap(target.Width, target.Height)
        Using g As Graphics = Graphics.FromImage(bmp)
            g.Clear(Color.Transparent)
            g.InterpolationMode = InterpolationMode.NearestNeighbor
            g.PixelOffsetMode = PixelOffsetMode.Half

            If placement = PastePlacement.Stretch Then
                g.DrawImage(image, 0, 0, target.Width, target.Height)
            Else
                Dim x As Integer = 0
                Dim y As Integer = 0
                If placement = PastePlacement.Center Then
                    x = (target.Width - image.Width) \ 2
                    y = (target.Height - image.Height) \ 2
                End If
                g.DrawImage(image, x, y, image.Width, image.Height)
            End If
        End Using
        Return bmp
    End Function

    Private Function CreateNewFramePath() As String
        Dim currSpr As SpriteData = TryCast(Me.Tag, SpriteData)
        If currSpr Is Nothing OrElse String.IsNullOrEmpty(currSpr.Path) Then Return Nothing

        Dim imagesFolder As String = Path.Combine(Path.GetDirectoryName(currSpr.Path), "images")
        If Not Directory.Exists(imagesFolder) Then Directory.CreateDirectory(imagesFolder)

        Dim baseName As String = Path.GetFileNameWithoutExtension(currSpr.Path)
        If baseName.EndsWith(".sprite", StringComparison.OrdinalIgnoreCase) Then
            baseName = baseName.Substring(0, baseName.Length - ".sprite".Length)
        End If

        Dim maxIndex As Integer = -1
        For Each fr As String In currSpr.Frames
            Dim name As String = Path.GetFileNameWithoutExtension(fr)
            If name.StartsWith(baseName & "_", StringComparison.OrdinalIgnoreCase) Then
                Dim suffix As String = name.Substring(baseName.Length + 1)
                Dim value As Integer = 0
                If Integer.TryParse(suffix, value) AndAlso value > maxIndex Then maxIndex = value
            End If
        Next

        Return Path.Combine(imagesFolder, baseName & "_" & (maxIndex + 1).ToString() & ".png")
    End Function

    ' Add: after the selected frame (or at the end). Insert: before it (or first).
    Private Sub AddEmptyFrame(Optional insertIndex As Integer = -1)
        Dim currSpr As SpriteData = TryCast(Me.Tag, SpriteData)
        If currSpr Is Nothing OrElse currSpr.Frames Is Nothing Then Return

        Dim framePath As String = CreateNewFramePath()
        If String.IsNullOrEmpty(framePath) Then Return

        Dim canvasSize As Size = GetCurrentCanvasSize()
        Dim index As Integer = insertIndex
        If index < 0 Then
            index = If(ListView1.SelectedItems.Count > 0, ListView1.SelectedItems(0).Index + 1, currSpr.Frames.Count)
        End If
        index = Math.Max(0, Math.Min(index, currSpr.Frames.Count))

        Dim blank As New Bitmap(canvasSize.Width, canvasSize.Height)
        Try
            Using g As Graphics = Graphics.FromImage(blank)
                g.Clear(Color.Transparent)
            End Using
            StageFrame(framePath, blank)
        Finally
            blank.Dispose()
        End Try

        currSpr.Frames.Insert(index, framePath)
        framesReordered = True
        ' Keep the new/current frame selected; the arrows still show this list
        ' action until the user explicitly selects a different frame.
        showListHistory = True
        ApplySequentialFrameNames(index, False)
        PushListHistory(If(insertIndex >= 0, "Insert Empty Frame", "Add Empty Frame"))
    End Sub

    Private Sub AddClipboardFrame()
        Dim images As New List(Of Image)()
        Try
            If Clipboard.ContainsFileDropList() Then
                For Each file As String In Clipboard.GetFileDropList()
                    Try
                        images.Add(Image.FromFile(file))
                    Catch
                    End Try
                Next
            End If

            If images.Count = 0 Then
                If Clipboard.ContainsData("PNG") Then
                    Dim ms As MemoryStream = TryCast(Clipboard.GetData("PNG"), MemoryStream)
                    If ms IsNot Nothing Then images.Add(Image.FromStream(ms))
                ElseIf Clipboard.ContainsImage() Then
                    images.Add(Clipboard.GetImage())
                End If
            End If
        Catch
        End Try

        If images.Count = 0 Then Return
        AddImages(images)
    End Sub

    ' Shared by clipboard paste and Add Image (file dialog).
    Private Sub AddImages(images As List(Of Image))
        Dim original As Size = GetCurrentCanvasSize()
        Dim sizeMode As PasteSizeMode = PasteSizeMode.NewSize
        Dim placement As PastePlacement = PastePlacement.Center

        Dim needsDialog As Boolean = False
        For Each img As Image In images
            If img IsNot Nothing AndAlso (img.Width <> original.Width OrElse img.Height <> original.Height) Then
                needsDialog = True
                Exit For
            End If
        Next

        If needsDialog Then
            Using dialog As New PasteDialog(original, New Size(images(0).Width, images(0).Height))
                If dialog.ShowDialog(Me) <> DialogResult.OK Then
                    For Each img As Image In images
                        If img IsNot Nothing Then img.Dispose()
                    Next
                    Return
                End If
                sizeMode = dialog.SizeMode
                placement = dialog.Placement
            End Using
        End If

        Dim currSpr As SpriteData = TryCast(Me.Tag, SpriteData)
        If currSpr Is Nothing OrElse currSpr.Frames Is Nothing Then
            For Each img As Image In images
                If img IsNot Nothing Then img.Dispose()
            Next
            Return
        End If

        ' New Size / Maximal Size apply to the whole sprite, not just the new
        ' frame, so every frame keeps the same resolution.
        If sizeMode <> PasteSizeMode.Original Then
            Dim targetSize As Size = If(sizeMode = PasteSizeMode.NewSize,
                                        New Size(images(0).Width, images(0).Height),
                                        New Size(Math.Max(original.Width, images(0).Width),
                                                 Math.Max(original.Height, images(0).Height)))

            For Each framePath As String In currSpr.Frames
                Dim img As Bitmap = Nothing
                If frameImageCache.ContainsKey(framePath) Then
                    img = DirectCast(frameImageCache(framePath).Clone(), Bitmap)
                Else
                    img = ImagePreviewHelpers.LoadBitmapUnlocked(framePath)
                End If

                If img IsNot Nothing Then
                    If img.Width <> targetSize.Width OrElse img.Height <> targetSize.Height Then
                        Dim resized As Bitmap = ResizeFrameTo(img, targetSize, placement)
                        StageFrame(framePath, resized)
                        resized.Dispose()
                        framesReordered = True
                    End If
                    img.Dispose()
                End If
            Next

            original = targetSize
            pendingCanvasSize = targetSize
        End If

        ' Paste follows the Add behaviour: after the selected frame / at the end.
        Dim index As Integer = If(ListView1.SelectedItems.Count > 0, ListView1.SelectedItems(0).Index + 1, currSpr.Frames.Count)

        ' Each pasted image is its own history step, so one Undo reverts one
        ' image even when several were pasted at once.
        For Each source As Image In images
            If source Is Nothing Then Continue For

            Dim built As Bitmap = BuildPastedBitmap(source, original, sizeMode, placement)
            Dim path As String = CreateNewFramePath()
            If Not String.IsNullOrEmpty(path) Then
                StageFrame(path, built)
                currSpr.Frames.Insert(index, path)
                pasteSources(path) = DirectCast(built.Clone(), Bitmap)

                framesReordered = True
                showListHistory = True
                ApplySequentialFrameNames(index, False)

                Dim finalPath As String = currSpr.Frames(index)
                PushListHistory("Paste Image (" & sizeMode.ToString() & ", " & placement.ToString() & ")",
                                sizeMode, placement, New List(Of String) From {finalPath})
                index += 1
            End If
            built.Dispose()
            source.Dispose()
        Next
    End Sub

    Private Sub AddToolStripButton_Click(sender As Object, e As EventArgs) Handles AddToolStripButton.Click
        AddEmptyFrame()
    End Sub

    Private Sub InsertToolStripButton_Click(sender As Object, e As EventArgs) Handles InsertToolStripButton.Click
        Dim index As Integer = If(ListView1.SelectedItems.Count > 0, ListView1.SelectedItems(0).Index, 0)
        AddEmptyFrame(index)
    End Sub

    Private Sub PasteToolStripButton_Click(sender As Object, e As EventArgs) Handles PasteToolStripButton.Click
        AddClipboardFrame()
    End Sub

    Private Sub AddImageToolStripButton_Click(sender As Object, e As EventArgs) Handles AddImageToolStripButton.Click
        Dim images As New List(Of Image)()

        Using ofd As New OpenFileDialog()
            ofd.Filter = "Images (*.png;*.jpg;*.jpeg;*.gif;*.bmp)|*.png;*.jpg;*.jpeg;*.gif;*.bmp|All files (*.*)|*.*"
            ofd.Multiselect = True

            If ofd.ShowDialog(Me) <> DialogResult.OK Then Return

            For Each file As String In ofd.FileNames
                Try
                    images.Add(Image.FromFile(file))
                Catch
                End Try
            Next
        End Using

        If images.Count = 0 Then Return
        AddImages(images)
    End Sub

    Private Sub OpenToolStripButton_Click(sender As Object, e As EventArgs) Handles OpenToolStripButton.Click
        If ListView1.SelectedItems.Count = 0 Then Return

        Dim source As Image = Nothing
        Using ofd As New OpenFileDialog()
            ofd.Filter = "Images (*.png;*.jpg;*.jpeg;*.gif;*.bmp)|*.png;*.jpg;*.jpeg;*.gif;*.bmp|All files (*.*)|*.*"
            If ofd.ShowDialog(Me) <> DialogResult.OK Then Return

            Try
                source = Image.FromFile(ofd.FileName)
            Catch ex As Exception
                MsgBox("Could not open image: " & ex.Message, MsgBoxStyle.Exclamation, "Open Image")
                Return
            End Try
        End Using

        If source Is Nothing Then Return

        Dim framePath As String = TryCast(ListView1.SelectedItems(0).Tag, String)
        Dim original As Size = GetCurrentCanvasSize()
        Dim sizeMode As PasteSizeMode = PasteSizeMode.NewSize
        Dim placement As PastePlacement = PastePlacement.Center

        If source.Width <> original.Width OrElse source.Height <> original.Height Then
            Using dialog As New PasteDialog(original, source.Size)
                If dialog.ShowDialog(Me) <> DialogResult.OK Then
                    source.Dispose()
                    Return
                End If
                sizeMode = dialog.SizeMode
                placement = dialog.Placement
            End Using
        End If

        Dim built As Bitmap = BuildPastedBitmap(source, original, sizeMode, placement)
        source.Dispose()

        StageFrame(framePath, built)
        built.Dispose()

        framesReordered = True
        showListHistory = True
        LoadItems(ListView1.SelectedItems(0).Index)
        PushListHistory("Open Image")
    End Sub

    Private Sub NewToolStripButton_Click(sender As Object, e As EventArgs) Handles NewToolStripButton.Click
        Dim currSpr As SpriteData = TryCast(Me.Tag, SpriteData)
        If currSpr Is Nothing OrElse currSpr.Frames Is Nothing OrElse currSpr.Frames.Count = 0 Then Return

        Dim currentSize As Size = GetCurrentCanvasSize()
        Using dialog As New NewImageDialog(currentSize.Width, currentSize.Height)
            If dialog.ShowDialog(Me) <> DialogResult.OK Then Return

            Dim target As New Size(dialog.TargetWidth, dialog.TargetHeight)
            For Each framePath As String In currSpr.Frames
                Dim blank As New Bitmap(target.Width, target.Height)
                Using g As Graphics = Graphics.FromImage(blank)
                    g.Clear(Color.Transparent)
                End Using
                StageFrame(framePath, blank)
                blank.Dispose()
            Next

            framesReordered = True
            pendingCanvasSize = target
            showListHistory = True
            LoadItems(If(ListView1.SelectedItems.Count > 0, ListView1.SelectedItems(0).Index, -1))
            PushListHistory("New Frames")
        End Using
    End Sub

    Private Sub SaveFrameToolStripButton_Click(sender As Object, e As EventArgs) Handles SaveFrameToolStripButton.Click
        If ListView1.SelectedItems.Count = 0 Then Return

        Dim framePath As String = TryCast(ListView1.SelectedItems(0).Tag, String)
        Dim image As Bitmap = GetFrameImage(framePath)
        If image Is Nothing Then Return

        Using sfd As New SaveFileDialog()
            sfd.Filter = "PNG Image (*.png)|*.png|Bitmap Image (*.bmp)|*.bmp|JPEG Image (*.jpg)|*.jpg"
            sfd.DefaultExt = "png"
            sfd.FileName = Path.GetFileName(framePath)

            If sfd.ShowDialog(Me) = DialogResult.OK Then
                Dim fmt As ImageFormat = ImageFormat.Png
                Select Case Path.GetExtension(sfd.FileName).ToLower()
                    Case ".bmp"
                        fmt = ImageFormat.Bmp
                    Case ".jpg", ".jpeg"
                        fmt = ImageFormat.Jpeg
                End Select

                Try
                    image.Save(sfd.FileName, fmt)
                Catch ex As Exception
                    MsgBox("Save failed: " & ex.Message, MsgBoxStyle.Critical, "Save failed")
                End Try
            End If
        End Using

        image.Dispose()
    End Sub

    Private Sub CopyToolStripButton_Click(sender As Object, e As EventArgs) Handles CopyToolStripButton.Click
        CopySelectedFrame()
    End Sub

    Private Sub CutToolStripButton_Click(sender As Object, e As EventArgs) Handles CutToolStripButton.Click
        If CopySelectedFrame() Then RemoveSelectedFrame()
    End Sub

    ' Copies the real frame image (transparent background, no checkerboard).
    Private Function CopySelectedFrame() As Boolean
        If ListView1.SelectedItems.Count = 0 Then Return False

        Dim framePath As String = TryCast(ListView1.SelectedItems(0).Tag, String)
        Dim frameImage As Bitmap = GetFrameImage(framePath)
        If frameImage Is Nothing Then Return False

        Try
            Dim data As New DataObject()
            data.SetData(DataFormats.Bitmap, True, frameImage)

            Using ms As New MemoryStream()
                frameImage.Save(ms, ImageFormat.Png)
                data.SetData("PNG", False, ms)
                Clipboard.SetDataObject(data, True)
            End Using
        Finally
            frameImage.Dispose()
        End Try

        Return True
    End Function

    ' Bounding box of every non-transparent pixel.
    Private Function GetContentBounds(image As Bitmap) As Rectangle
        Dim rect As New Rectangle(0, 0, image.Width, image.Height)
        Dim data As BitmapData = image.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb)
        Dim bytes(Math.Abs(data.Stride) * image.Height - 1) As Byte

        Try
            Marshal.Copy(data.Scan0, bytes, 0, bytes.Length)

            Dim minX As Integer = image.Width
            Dim minY As Integer = image.Height
            Dim maxX As Integer = -1
            Dim maxY As Integer = -1

            For y As Integer = 0 To image.Height - 1
                Dim row As Integer = y * data.Stride
                For x As Integer = 0 To image.Width - 1
                    If bytes(row + x * 4 + 3) <> 0 Then
                        If x < minX Then minX = x
                        If x > maxX Then maxX = x
                        If y < minY Then minY = y
                        If y > maxY Then maxY = y
                    End If
                Next
            Next

            If maxX < 0 Then Return Rectangle.Empty
            Return New Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1)
        Finally
            image.UnlockBits(data)
        End Try
    End Function

    ' Crops away transparent borders on every frame, then places each frame's
    ' content on one shared canvas so all frames keep a single resolution.
    Private Sub CropAllFrames()
        Dim currSpr As SpriteData = TryCast(Me.Tag, SpriteData)
        If currSpr Is Nothing OrElse currSpr.Frames Is Nothing OrElse currSpr.Frames.Count = 0 Then Return

        Dim sources As New List(Of Bitmap)()
        Dim bounds As New List(Of Rectangle)()
        Dim width As Integer = 1
        Dim height As Integer = 1

        For Each path As String In currSpr.Frames
            Dim img As Bitmap = Nothing
            If frameImageCache.ContainsKey(path) Then
                img = DirectCast(frameImageCache(path).Clone(), Bitmap)
            Else
                img = ImagePreviewHelpers.LoadBitmapUnlocked(path)
            End If
            If img Is Nothing Then Continue For

            Dim box As Rectangle = GetContentBounds(img)
            ' A fully transparent frame has no content to preserve: give it a
            ' minimal box so it cannot force the shared canvas back to full size.
            If box.IsEmpty Then box = New Rectangle(0, 0, 1, 1)
            sources.Add(img)
            bounds.Add(box)
            width = Math.Max(width, box.Width)
            height = Math.Max(height, box.Height)
        Next

        If sources.Count = 0 Then Return

        Dim canvasSize As New Size(width, height)
        For i As Integer = 0 To sources.Count - 1
            Dim cropped As New Bitmap(width, height)
            Using g As Graphics = Graphics.FromImage(cropped)
                g.Clear(Color.Transparent)
                g.InterpolationMode = InterpolationMode.NearestNeighbor
                g.PixelOffsetMode = PixelOffsetMode.Half
                g.DrawImage(sources(i), New Rectangle(0, 0, width, height), bounds(i), GraphicsUnit.Pixel)
            End Using
            StageFrame(currSpr.Frames(i), cropped)
            cropped.Dispose()
            sources(i).Dispose()
        Next

        framesReordered = True
        pendingCanvasSize = canvasSize
        showListHistory = True
        LoadItems(If(ListView1.SelectedItems.Count > 0, ListView1.SelectedItems(0).Index, -1))
        PushListHistory("Crop Frames")
    End Sub

    Private Sub CropToolStripMenuItem_Click(sender As Object, e As EventArgs) Handles CropToolStripMenuItem.Click
        CropAllFrames()
    End Sub

    ' Clipboard shortcuts handled before WinForms can play the default beep.
    Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
        If TypeOf Me.ActiveControl Is TextBoxBase Then Return MyBase.ProcessCmdKey(msg, keyData)

        If (keyData And Keys.Control) = Keys.Control Then
            Select Case keyData And Keys.KeyCode
                Case Keys.C
                    CopySelectedFrame()
                    Return True
                Case Keys.X
                    If CopySelectedFrame() Then RemoveSelectedFrame()
                    Return True
                Case Keys.V
                    AddClipboardFrame()
                    Return True
            End Select
        ElseIf (keyData And Keys.KeyCode) = Keys.Delete Then
            RemoveSelectedFrame()
            Return True
        End If

        Return MyBase.ProcessCmdKey(msg, keyData)
    End Function

    Private Sub ProjectForm_KeyDown(sender As Object, e As KeyEventArgs) Handles Me.KeyDown
        If Not e.Control Then
            If e.KeyCode = Keys.Delete Then
                RemoveSelectedFrame()
                e.Handled = True
            End If
            Return
        End If

        If e.KeyCode = Keys.V Then
            AddClipboardFrame()
            e.Handled = True
        ElseIf e.KeyCode = Keys.C Then
            CopySelectedFrame()
            e.Handled = True
        ElseIf e.KeyCode = Keys.X Then
            If CopySelectedFrame() Then RemoveSelectedFrame()
            e.Handled = True
        End If
    End Sub

    Private Sub BackToolStripSplitButton_ButtonClick(sender As Object, e As EventArgs) Handles BackToolStripSplitButton.ButtonClick
        If ShouldUseListHistory() Then
            RestoreListHistory(listHistoryIndex - 1)
        Else
            Form1.MoveFrameHistory(SelectedFramePath(), -1)
            UpdateFramePreview()
            UpdateHistoryButtons()
        End If
    End Sub

    Private Sub FowardToolStripSplitButton_ButtonClick(sender As Object, e As EventArgs) Handles FowardToolStripSplitButton.ButtonClick
        If ShouldUseListHistory() Then
            RestoreListHistory(listHistoryIndex + 1)
        Else
            Form1.MoveFrameHistory(SelectedFramePath(), 1)
            UpdateFramePreview()
            UpdateHistoryButtons()
        End If
    End Sub

    Private Sub ListView1_SelectedIndexChanged(sender As Object, e As EventArgs) Handles ListView1.SelectedIndexChanged
        If ListView1.SelectedItems.Count > 0 Then
            NextFrameToolStripButton.Enabled = True
            SecondFrameToolStripButton.Enabled = True
        Else
            NextFrameToolStripButton.Enabled = False
            SecondFrameToolStripButton.Enabled = False
        End If
    End Sub
End Class