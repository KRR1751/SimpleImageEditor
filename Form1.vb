Imports System.Collections.Generic
Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Linq
Imports System.Reflection
Imports System.Runtime.InteropServices
Imports System.Security.Cryptography
Imports System.Text
Imports System.Windows.Forms

Public Class Form1
    Implements IMessageFilter
    Private canvasBitmap As Bitmap
    Private gCanvas As Graphics
    Private isDrawing As Boolean = False
    Private isPanning As Boolean = False
    Private isMovingSelection As Boolean = False
    Private isResizingSelection As Boolean = False
    Private isModified As Boolean = False
    Private isBusy As Boolean = False
    Private currentFilePath As String = String.Empty

    Public ScrollByPixel As Boolean = True

    Private Enum HandleType
        None
        TopLeft
        TopRight
        BottomLeft
        BottomRight
        Rotate
    End Enum

    Private activeHandle As HandleType = HandleType.None
    Private isRotatingSelection As Boolean = False
    Private rotationStartAngle As Single = 0.0F
    Private rotationStartPointerAngle As Single = 0.0F

    Private floatingBuffer As Bitmap = Nothing
    Private originalFloatingBuffer As Bitmap = Nothing
    Private floatingBounds As Rectangle
    ' Unrotated size of the floating image (resize keeps this, rotation does not).
    Private selectionSourceSize As Size = Size.Empty
    ' History entry created when a selection was lifted; merged with the commit so
    ' moving/rotating a selection is a single undo step.
    Private floatingHistoryIndex As Integer = -1

    Private historyList As New List(Of HistoryItem)()
    Private historyIndex As Integer = -1
    Private Const MaxUndoSteps As Integer = 500
    Private Const MaxHistoryBytes As Long = 268435456L ' 256 MB
    Private historyBytes As Long = 0

    Private Const HistoryTileSize As Integer = 32
    Private strokeBeforeBitmap As Bitmap = Nothing
    Private strokeDirtyRect As Rectangle = Rectangle.Empty
    Private strokeCaptureActive As Boolean = False
    ' Previews are rasterised at canvas resolution and then scaled with the same
    ' NearestNeighbour path as the committed pixels, so they look identical.
    Private shapePreviewBitmap As Bitmap = Nothing

    ' Gradient strokes are accumulated in a transparent buffer and composited
    ' only once on release, so overlapping stamps cannot multiply transparency.
    Private gradientStrokeBmp As Bitmap = Nothing
    Private gradientStrokeLast As Point = Point.Empty
    Private gradientStrokeStart As Point = Point.Empty
    Private gradientWeights As Single() = Nothing
    Private curveLineHistoryIndex As Integer = -1

    Private triangleState As Integer = 0
    Private triA As Point
    Private triB As Point
    Private triC As Point
    Private triangleLineHistoryIndex As Integer = -1
    Private fillModeRadios As New List(Of RadioButton)()
    Private opacitySlider1 As MiniSlider = Nothing
    Private opacitySlider2 As MiniSlider = Nothing
    Private sizeSlider As MiniSlider = Nothing
    Private toleranceSlider As MiniSlider = Nothing
    Private angleSlider As MiniSlider = Nothing
    Private roundnessSlider As MiniSlider = Nothing

    Public btnUndo As ToolStripSplitButton
    Public btnRedo As ToolStripSplitButton

    Private shapeStartPoint As Point
    Private shapeEndPoint As Point

    Private curveState As Integer = 0
    Private curveStart As Point
    Private curveEnd As Point
    Private curveControl1 As Point
    Private curveControl2 As Point

    Private lassoPoints As New List(Of Point)()
    Private brushMaskBmp As Bitmap = Nothing
    Private gBrushMask As Graphics = Nothing

    Public SelectionPath As New GraphicsPath()
    Public ActiveText As ActiveTextObject = Nothing
    Public WandTolerance As Integer = 0
    Public WandColorOnly As Boolean = False
    Public KeepSquareResize As Boolean = False
    Public ActiveTextFont As Font = New Font("Arial", 16.0F, FontStyle.Regular)
    Public ActiveTextAlignment As StringAlignment = StringAlignment.Near
    Public TextTransparentBackground As Boolean = True

    Private WithEvents antsTimer As New Timer()
    Private dashOffset As Single = 0.0F

    Private zoomFactor As Single = 1.0F
    Private panOffset As PointF = New PointF(0, 0)
    Private startPanPoint As Point
    Private lastCanvasPoint As Point
    Private lastMovePoint As Point
    Private _centerCanvasInViewport As Boolean = False
    Private statusInfoLabel As ToolStripStatusLabel = Nothing
    Private resolutionStatusLabel As ToolStripStatusLabel = Nothing

    Public Property CenterCanvasInViewport As Boolean
        Get
            Return _centerCanvasInViewport
        End Get
        Set(value As Boolean)
            If _centerCanvasInViewport = value Then Return
            _centerCanvasInViewport = value
            If picCanvas IsNot Nothing Then
                ClampPanOffset()
                UpdateScrollbars()
                picCanvas.Invalidate()
            End If
        End Set
    End Property

    Public PrimaryColor As Color = Color.Black
    Public SecondaryColor As Color = Color.White
    Private activeColor As Color
    Private isRightClickDraw As Boolean = False

    Public CheckerColor1 As Color = Color.LightGray
    Public CheckerColor2 As Color = Color.White
    Public CheckerSize As Integer = 16
    Private checkerBrush As TextureBrush

    Public ShowGrid As Boolean = True
    ' Remembered across openings of the editor within the same session.
    Private Shared rememberedShowLastFrame As Boolean = False

    Public ShowLastFrameAsBackground As Boolean = False

    ' Onion-skin preview of the previous frame. The bitmap is cached until the
    ' frame path or its staged edit stamp changes; the caller must not dispose it.
    Private lastFramePreviewBitmap As Bitmap = Nothing
    Private lastFramePreviewPath As String = ""
    Private lastFramePreviewStamp As Long = -1
    Private lastFrameAttributes As ImageAttributes = Nothing
    Private Const LastFrameOpacity As Single = 0.35F

    Public GridMinZoom As Single = 8.0F
    Public GridLineWidth As Single = 1.0F
    Public GridColor As Color = Color.FromArgb(50, 0, 0, 0)

    Public CurrentTool As ToolType = ToolType.Pencil
    Public CurrentShapeFill As ShapeFillMode = ShapeFillMode.OutlineOnly
    Public BrushSize As Integer = 5
    Public Roundness As Integer = 0
    Public IsReplaceMode As Boolean = True

    Private updatingScrollbars As Boolean = False
    Private selectionAngle As Single = 0.0F
    Private isUpdatingAngleControl As Boolean = False
    Private gridBrush As TextureBrush = Nothing
    Private ReadOnly canvasLock As New Object()

    Private Function WithOpacity(base As Color, opacity As Integer) As Color
        Dim a As Integer = Math.Max(0, Math.Min(255, opacity))
        Return Color.FromArgb(a, base.R, base.G, base.B)
    End Function

    Private Function EffectivePrimaryColor() As Color
        Return WithOpacity(PrimaryColor, CInt(NumOpacity1.Value))
    End Function

    Private Function EffectiveSecondaryColor() As Color
        Dim op As Integer = If(Chk_OpacitySync IsNot Nothing AndAlso Chk_OpacitySync.Checked,
                               CInt(NumOpacity1.Value), CInt(NumOpacity2.Value))
        Return WithOpacity(SecondaryColor, op)
    End Function

    Private Function GetPrimaryColor() As Color
        Return If(isRightClickDraw, EffectiveSecondaryColor(), EffectivePrimaryColor())
    End Function

    Private Function GetSecondaryColor() As Color
        Return If(isRightClickDraw, EffectivePrimaryColor(), EffectiveSecondaryColor())
    End Function

    Public Sub RecreateGridBrush()
        If gridBrush IsNot Nothing Then gridBrush.Dispose()

        Dim size As Integer = CInt(zoomFactor)
        If size < 2 Then Return

        Dim bmp As New Bitmap(size, size)
        Using g As Graphics = Graphics.FromImage(bmp)
            g.Clear(Color.Transparent)
            Using p As New Pen(GridColor, 1.0F)
                g.DrawLine(p, 0, 0, size, 0)
                g.DrawLine(p, 0, 0, 0, size)
            End Using
        End Using
        gridBrush = New TextureBrush(bmp)
    End Sub

    Private Function IsSelectionTool(tool As ToolType) As Boolean
        Return tool = ToolType.SelectRect OrElse tool = ToolType.SelectLasso OrElse tool = ToolType.SelectMagicWand OrElse tool = ToolType.SelectBrush
    End Function

    Private Sub BeginBusy(message As String)
        isBusy = True
        Me.UseWaitCursor = True
        picCanvas.Enabled = False

        If StatusStrip1 IsNot Nothing Then
            StatusStrip1.Items.Clear()
            EnsureStatusLabels()
            statusInfoLabel.Text = message
            Dim pb As New ToolStripProgressBar()
            pb.Style = ProgressBarStyle.Marquee
            pb.MarqueeAnimationSpeed = 30
            StatusStrip1.Items.Add(statusInfoLabel)
            StatusStrip1.Items.Add(pb)
            StatusStrip1.Items.Add(resolutionStatusLabel)
            StatusStrip1.Refresh()
        End If
        Application.DoEvents()
    End Sub

    Private Sub EndBusy()
        isBusy = False
        Me.UseWaitCursor = False
        picCanvas.Enabled = True

        If StatusStrip1 IsNot Nothing Then
            StatusStrip1.Items.Clear()
            EnsureStatusLabels()
            statusInfoLabel.Text = "Ready"
            StatusStrip1.Items.Add(statusInfoLabel)
            StatusStrip1.Items.Add(resolutionStatusLabel)
        End If
    End Sub

    Private Sub EnsureStatusLabels()
        If statusInfoLabel Is Nothing Then
            statusInfoLabel = New ToolStripStatusLabel("Ready")
        End If
        If resolutionStatusLabel Is Nothing Then
            resolutionStatusLabel = New ToolStripStatusLabel() With {
                .Spring = True,
                .TextAlign = ContentAlignment.MiddleRight
            }
        End If
        If canvasBitmap IsNot Nothing Then
            resolutionStatusLabel.Text = $"Image: {canvasBitmap.Width} x {canvasBitmap.Height} px"
        End If
    End Sub

    Private Sub UpdateResolutionStatus()
        If StatusStrip1 Is Nothing OrElse canvasBitmap Is Nothing Then Return
        EnsureStatusLabels()
        If StatusStrip1.Items.IndexOf(statusInfoLabel) < 0 Then
            StatusStrip1.Items.Add(statusInfoLabel)
        End If
        If StatusStrip1.Items.IndexOf(resolutionStatusLabel) < 0 Then
            StatusStrip1.Items.Add(resolutionStatusLabel)
        End If
        resolutionStatusLabel.Text = $"Image: {canvasBitmap.Width} x {canvasBitmap.Height} px"
    End Sub

    Public CurrentLoadedImage As String = String.Empty

    ' Set by ProjectForm/PreviewForm so the editor can walk the sprite's frames.
    Public CurrentLoadedSprite As SpriteData = Nothing

    Private currentFrameIndex As Integer = 0
    Private closingViaConfirm As Boolean = False

    ' History for each frame survives switching frames and reopening the same
    ' frame. It lives until Clear History or until the owning form is closed.
    Private Shared ReadOnly frameHistoryStore As New Dictionary(Of String, FrameHistoryState)()

    Private Class FrameHistoryState
        Public Property History As List(Of HistoryItem)
        Public Property Index As Integer
        Public Property Bytes As Long
        Public Property Canvas As Bitmap
        Public Property Dirty As Boolean = False
        Public Property StagedStamp As Long = -1
    End Class

    ' Latest unsaved canvas of the frame that was just left, used by the
    ' previous-frame background so it shows edits even before saving.
    Private lastEditedCanvas As Bitmap = Nothing
    Private lastEditedPath As String = ""

    Private Class NumericValue
        Public Property Value As Decimal
        Public Property Decimals As Integer

        Public Sub New(value As Decimal, decimals As Integer)
            Me.Value = value
            Me.Decimals = decimals
        End Sub
    End Class

    Private Class RememberedFormSettings
        Public Property Tool As ToolType = ToolType.Pencil
        Public Property FillMode As ShapeFillMode = ShapeFillMode.OutlineOnly
        Public Property Numerics As New Dictionary(Of String, NumericValue)()
        Public Property PrimaryColor As Color = Color.Black
        Public Property SecondaryColor As Color = Color.White
        Public Property Favorites As New List(Of Color)()
        Public Property ShowGrid As Boolean = True
        Public Property CheckerColor1 As Color = Color.LightGray
        Public Property CheckerColor2 As Color = Color.White
        Public Property CheckerSize As Integer = 16
        Public Property WindowStateValue As FormWindowState = FormWindowState.Normal
        Public Property RadioStates As New Dictionary(Of String, Boolean)()
        Public Property FontName As String = "Arial"
        Public Property FontSize As Single = 16.0F
        Public Property FontStyleValue As FontStyle = FontStyle.Regular
    End Class

    Private Shared rememberedSettings As RememberedFormSettings = Nothing

    Private Sub RememberSettings()
        Dim settings As New RememberedFormSettings()
        settings.Tool = CurrentTool
        settings.FillMode = CurrentShapeFill
        settings.PrimaryColor = PrimaryColor
        settings.SecondaryColor = SecondaryColor
        settings.ShowGrid = ShowGrid
        settings.CheckerColor1 = CheckerColor1
        settings.CheckerColor2 = CheckerColor2
        settings.CheckerSize = CheckerSize
        settings.WindowStateValue = Me.WindowState
        settings.Favorites.AddRange(favoriteColors)
        If ActiveTextFont IsNot Nothing Then
            settings.FontName = ActiveTextFont.Name
            settings.FontSize = ActiveTextFont.Size
            settings.FontStyleValue = ActiveTextFont.Style
        End If

        For Each ctl As Control In AllControlsRecursive(Me.Controls)
            If TypeOf ctl Is RadioButton Then
                settings.RadioStates(ctl.Name) = DirectCast(ctl, RadioButton).Checked
            End If
        Next

        CollectNumericValues(Me.Controls, settings.Numerics)
        rememberedSettings = settings
    End Sub

    Private Function AllControlsRecursive(controls As Control.ControlCollection) As List(Of Control)
        Dim result As New List(Of Control)()
        For Each ctl As Control In controls
            result.Add(ctl)
            If ctl.HasChildren Then result.AddRange(AllControlsRecursive(ctl.Controls))
        Next
        Return result
    End Function

    Private Sub CollectNumericValues(controls As Control.ControlCollection, target As Dictionary(Of String, NumericValue))
        For Each ctl As Control In controls
            If TypeOf ctl Is NumericUpDown Then
                Dim numeric As NumericUpDown = DirectCast(ctl, NumericUpDown)
                If Not String.IsNullOrEmpty(numeric.Name) Then
                    target(numeric.Name) = New NumericValue(numeric.Value, numeric.DecimalPlaces)
                End If
            End If
            If ctl.HasChildren Then CollectNumericValues(ctl.Controls, target)
        Next
    End Sub

    Private Sub RestoreRememberedSettings()
        If rememberedSettings Is Nothing Then Return

        CurrentTool = rememberedSettings.Tool
        CurrentShapeFill = rememberedSettings.FillMode
        PrimaryColor = rememberedSettings.PrimaryColor
        SecondaryColor = rememberedSettings.SecondaryColor
        ShowGrid = rememberedSettings.ShowGrid
        CheckerColor1 = rememberedSettings.CheckerColor1
        CheckerColor2 = rememberedSettings.CheckerColor2
        CheckerSize = rememberedSettings.CheckerSize

        favoriteColors.Clear()
        favoriteColors.AddRange(rememberedSettings.Favorites)
        activeColor = PrimaryColor

        Try
            ActiveTextFont = New Font(rememberedSettings.FontName, rememberedSettings.FontSize,
                                      rememberedSettings.FontStyleValue)
        Catch
            ActiveTextFont = New Font("Arial", 16.0F, FontStyle.Regular)
        End Try

        ApplyNumericValues(Me.Controls, rememberedSettings.Numerics)

        For Each control As Control In AllControlsRecursive(Me.Controls)
            If TypeOf control Is RadioButton Then
                Dim checkedState As Boolean = False
                If rememberedSettings.RadioStates.TryGetValue(control.Name, checkedState) Then
                    DirectCast(control, RadioButton).Checked = checkedState
                End If
            End If
        Next

        If rememberedSettings.WindowStateValue <> FormWindowState.Minimized Then
            Me.WindowState = rememberedSettings.WindowStateValue
        End If

        If ComboBox1 IsNot Nothing Then
            For i As Integer = 0 To ComboBox1.Items.Count - 1
                If ComboBox1.Items(i).ToString() = CurrentTool.ToString() Then
                    ComboBox1.SelectedIndex = i
                    Exit For
                End If
            Next
        End If

        For Each radio As RadioButton In fillModeRadios
            radio.Checked = (CInt(radio.Tag) = CInt(CurrentShapeFill))
        Next

        RecreateCheckerBrush()
        UpdateTools()
        picCanvas.Invalidate()
    End Sub

    Private Sub ApplyNumericValues(controls As Control.ControlCollection, values As Dictionary(Of String, NumericValue))
        For Each ctl As Control In controls
            If TypeOf ctl Is NumericUpDown Then
                Dim numeric As NumericUpDown = DirectCast(ctl, NumericUpDown)
                Dim saved As NumericValue = Nothing
                If values.TryGetValue(numeric.Name, saved) Then
                    numeric.DecimalPlaces = saved.Decimals
                    numeric.Value = Math.Max(numeric.Minimum, Math.Min(numeric.Maximum, saved.Value))
                End If
            End If
            If ctl.HasChildren Then ApplyNumericValues(ctl.Controls, values)
        Next
    End Sub

    Private Sub Form1_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        Me.KeyPreview = True
        Application.AddMessageFilter(Me)

        Dim prop As PropertyInfo = GetType(PictureBox).GetProperty("DoubleBuffered", BindingFlags.Instance Or BindingFlags.NonPublic)
        If prop IsNot Nothing Then
            prop.SetValue(picCanvas, True, Nothing)
        End If

        RecreateCheckerBrush()
        InitCanvas(1920, 1080)
        Me.SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.UserPaint Or ControlStyles.OptimizedDoubleBuffer, True)

        InitFillModeUI()
        InitMiniSliders()
        LoadUI()
        LoadIcons()

        If CurrentLoadedImage <> String.Empty AndAlso
           (File.Exists(CurrentLoadedImage) OrElse ProjectForm.HasStagedFrame(CurrentLoadedImage)) Then
            If Me.Owner IsNot Nothing Then Me.Owner.Visible = False

            If CurrentLoadedSprite IsNot Nothing AndAlso CurrentLoadedSprite.Frames IsNot Nothing Then
                currentFrameIndex = CurrentLoadedSprite.Frames.IndexOf(CurrentLoadedImage)
                If currentFrameIndex < 0 Then currentFrameIndex = 0
            End If

            LoadFrameStateForCurrent()
        End If

        antsTimer.Interval = 50
        antsTimer.Start()

        For Each s As String In [Enum].GetNames(GetType(ToolType))
            ComboBox1.Items.Add(s)
        Next

        RestoreRememberedSettings()
        isModified = False
    End Sub

    ' Mouse wheel over a slider changes it even when the slider has no focus.
    Private Function GetSliderAtScreenPoint(pt As Point) As MiniSlider
        For Each s As MiniSlider In {opacitySlider1, opacitySlider2, sizeSlider, toleranceSlider, angleSlider, roundnessSlider}
            If s IsNot Nothing AndAlso s.Visible AndAlso s.Enabled AndAlso
               New Rectangle(s.PointToScreen(Point.Empty), s.Size).Contains(pt) Then
                Return s
            End If
        Next
        Return Nothing
    End Function

    Public Function PreFilterMessage(ByRef m As Message) As Boolean Implements IMessageFilter.PreFilterMessage
        If m.Msg = &H20A Then ' WM_MOUSEWHEEL
            Dim p As Long = m.LParam.ToInt64()
            Dim pt As New Point(CInt(p And &HFFFF), CInt((p >> 16) And &HFFFF))
            Dim slider As MiniSlider = GetSliderAtScreenPoint(pt)
            If slider IsNot Nothing Then
                ' The wheel delta is a signed 16-bit value in the high word.
                Dim w As Long = m.WParam.ToInt64() And &HFFFFFFFFL
                Dim hi As Integer = CInt((w >> 16) And &HFFFFL)
                If hi >= &H8000 Then hi -= &H10000
                slider.ScrollBy(hi)
                Return True
            End If
        End If
        Return False
    End Function

    Private Sub Form1_FormClosing(sender As Object, e As FormClosingEventArgs) Handles MyBase.FormClosing
        If CurrentLoadedSprite IsNot Nothing Then
            ' The Confirm button saves silently; the normal Close button must ask.
            Dim shouldSave As Boolean = True
            Dim hasEdits As Boolean = isModified OrElse HasUnsavedFrameEdits()

            If Not closingViaConfirm AndAlso hasEdits Then
                Dim result As DialogResult = MessageBox.Show(
                    "Do you want to save the changes made to the frames?",
                    "Unsaved Changes",
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Question)

                If result = DialogResult.Cancel Then
                    e.Cancel = True
                    Return
                End If

                shouldSave = (result = DialogResult.Yes)
            End If

            If shouldSave Then
                CommitFloatingBuffer()
                If ActiveText IsNot Nothing Then CommitActiveTextToCanvas()
                SaveCurrentFrameState()
                SaveAllFrameEdits(hasEdits)
            End If

            isModified = False
        ElseIf isModified Then
            If CurrentLoadedImage IsNot Nothing AndAlso File.Exists(CurrentLoadedImage) Then
                If Not SaveImageFile(False) Then
                    e.Cancel = True
                End If
            Else
                Dim res As DialogResult = MessageBox.Show("You have unsaved changes. Do you want to save the image?", "Unsaved Changes", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning)
                If res = DialogResult.Yes Then

                    If Not SaveImageFile(True) Then
                        e.Cancel = True
                    End If

                ElseIf res = DialogResult.Cancel Then
                    e.Cancel = True
                End If
            End If
        End If

        RememberSettings()

        If lastEditedCanvas IsNot Nothing Then
            lastEditedCanvas.Dispose()
            lastEditedCanvas = Nothing
        End If

        If gradientStrokeBmp IsNot Nothing Then
            gradientStrokeBmp.Dispose()
            gradientStrokeBmp = Nothing
        End If

        Application.RemoveMessageFilter(Me)

        ' Do not dispose checkerBrush/gridBrush here: the form can still paint
        ' while the unsaved-changes dialog is up, which would use a dead brush.
        ClearLastFrameCache()
        If strokeBeforeBitmap IsNot Nothing Then
            strokeBeforeBitmap.Dispose()
            strokeBeforeBitmap = Nothing
        End If

        If Me.Owner IsNot Nothing Then
            Me.Owner.Visible = True
        End If
    End Sub

    ' The Shape group box had no controls; add the three fill modes at runtime.
    Private Sub InitFillModeUI()
        Dim labels As String() = {"Hollow", "Fill", "Fill (2nd colour)"}
        For i As Integer = 0 To labels.Length - 1
            Dim rb As New RadioButton()
            rb.Appearance = Appearance.Button
            rb.Text = labels(i)
            rb.AutoSize = False
            rb.Size = New Size(NumSize.Width, NumSize.Height + 5)
            rb.Tag = i
            rb.Location = New Point(6, 18 + i * 24)
            rb.Checked = (i = CInt(CurrentShapeFill))
            AddHandler rb.CheckedChanged, AddressOf FillModeRadio_CheckedChanged
            GB_Shape.Controls.Add(rb)
            fillModeRadios.Add(rb)
        Next
    End Sub

    ' Glues a MiniSlider directly underneath its NumericUpDown. Both controls use
    ' their parent's client coordinates, and the numeric's bounds have already been
    ' scaled by WinForms for the current DPI/font. Deriving the slider's geometry from
    ' those bounds keeps it below the numeric at any scale, with no hard-coded pixels.
    Private Sub PlaceSliderUnderNumeric(slider As MiniSlider, numeric As NumericUpDown)
        If slider Is Nothing OrElse numeric Is Nothing OrElse numeric.Parent Is Nothing Then Return

        ' Small gap and bar height as fractions of the (already scaled) numeric height.
        Dim gap As Integer = Math.Max(1, numeric.Height \ 8)
        Dim barHeight As Integer = Math.Max(2, numeric.Height / 1.5)
        slider.SetBounds(numeric.Left, numeric.Bottom + gap, numeric.Width, barHeight)
    End Sub

    Private Sub InitMiniSliders()
        opacitySlider1 = New MiniSlider()
        PlaceSliderUnderNumeric(opacitySlider1, NumOpacity1)
        opacitySlider1.Minimum = 0
        opacitySlider1.Maximum = 255
        opacitySlider1.Value = CInt(NumOpacity1.Value)
        opacitySlider1.FillColor = Color.FromArgb(0, 120, 215)
        AddHandler opacitySlider1.ValueChanged, AddressOf OpacitySlider1_ValueChanged
        GB_Opacity.Controls.Add(opacitySlider1)

        opacitySlider2 = New MiniSlider()
        PlaceSliderUnderNumeric(opacitySlider2, NumOpacity2)
        opacitySlider2.Minimum = 0
        opacitySlider2.Maximum = 255
        opacitySlider2.Value = CInt(NumOpacity2.Value)
        opacitySlider2.FillColor = Color.FromArgb(215, 120, 0)
        AddHandler opacitySlider2.ValueChanged, AddressOf OpacitySlider2_ValueChanged
        GB_Opacity.Controls.Add(opacitySlider2)

        sizeSlider = New MiniSlider()
        PlaceSliderUnderNumeric(sizeSlider, NumSize)
        sizeSlider.Minimum = CInt(NumSize.Minimum)
        sizeSlider.Maximum = CInt(NumSize.Maximum)
        sizeSlider.Value = CInt(NumSize.Value)
        sizeSlider.FillColor = Color.FromArgb(40, 160, 90)
        AddHandler sizeSlider.ValueChanged, AddressOf SizeSlider_ValueChanged
        GB_Size.Controls.Add(sizeSlider)

        toleranceSlider = New MiniSlider()
        PlaceSliderUnderNumeric(toleranceSlider, NumTolerance)
        toleranceSlider.Minimum = CInt(NumTolerance.Minimum)
        toleranceSlider.Maximum = CInt(NumTolerance.Maximum)
        toleranceSlider.Value = CInt(NumTolerance.Value)
        toleranceSlider.FillColor = Color.FromArgb(180, 120, 40)
        AddHandler toleranceSlider.ValueChanged, AddressOf ToleranceSlider_ValueChanged
        GB_Tolerance.Controls.Add(toleranceSlider)

        angleSlider = New MiniSlider()
        PlaceSliderUnderNumeric(angleSlider, NumAngle)
        angleSlider.Minimum = 0
        angleSlider.Maximum = 360
        angleSlider.Value = CInt(NumAngle.Value)
        angleSlider.FillColor = Color.FromArgb(150, 90, 200)
        AddHandler angleSlider.ValueChanged, AddressOf AngleSlider_ValueChanged
        GB_Selection.Controls.Add(angleSlider)

        NumRoundness.Minimum = 0
        NumRoundness.Maximum = 500
        NumRoundness.Value = Math.Min(NumRoundness.Maximum, Math.Max(NumRoundness.Minimum, Roundness))
        Roundness = CInt(NumRoundness.Value)
        roundnessSlider = New MiniSlider()
        PlaceSliderUnderNumeric(roundnessSlider, NumRoundness)
        roundnessSlider.Minimum = CInt(NumRoundness.Minimum)
        roundnessSlider.Maximum = CInt(NumRoundness.Maximum)
        roundnessSlider.Value = CInt(NumRoundness.Value)
        roundnessSlider.FillColor = Color.FromArgb(150, 90, 200)
        AddHandler roundnessSlider.ValueChanged, AddressOf RoundnessSlider_ValueChanged
        GB_Shape.Controls.Add(roundnessSlider)
        roundnessSlider.Visible = NumRoundness.Visible
    End Sub

    Private Sub AngleSlider_ValueChanged(sender As Object, e As EventArgs)
        If NumAngle.Value <> angleSlider.Value Then NumAngle.Value = angleSlider.Value
    End Sub

    Private Sub RoundnessSlider_ValueChanged(sender As Object, e As EventArgs)
        If NumRoundness.Value <> roundnessSlider.Value Then NumRoundness.Value = roundnessSlider.Value
    End Sub

    Private Sub NumRoundness_ValueChanged(sender As Object, e As EventArgs) Handles NumRoundness.ValueChanged
        Roundness = CInt(NumRoundness.Value)
        If roundnessSlider IsNot Nothing AndAlso roundnessSlider.Value <> Roundness Then
            roundnessSlider.Value = Roundness
        End If
        If picCanvas IsNot Nothing Then picCanvas.Invalidate()
    End Sub

    Private Sub SizeSlider_ValueChanged(sender As Object, e As EventArgs)
        If NumSize.Value <> sizeSlider.Value Then NumSize.Value = sizeSlider.Value
    End Sub

    Private Sub ToleranceSlider_ValueChanged(sender As Object, e As EventArgs)
        If NumTolerance.Value <> toleranceSlider.Value Then NumTolerance.Value = toleranceSlider.Value
    End Sub

    Private Sub OpacitySlider1_ValueChanged(sender As Object, e As EventArgs)
        If NumOpacity1.Value <> opacitySlider1.Value Then NumOpacity1.Value = opacitySlider1.Value
    End Sub

    Private Sub OpacitySlider2_ValueChanged(sender As Object, e As EventArgs)
        If NumOpacity2.Value <> opacitySlider2.Value Then NumOpacity2.Value = opacitySlider2.Value
    End Sub

    Private Sub FillModeRadio_CheckedChanged(sender As Object, e As EventArgs)
        Dim rb As RadioButton = TryCast(sender, RadioButton)
        If rb Is Nothing OrElse Not rb.Checked Then Return
        CurrentShapeFill = DirectCast(CInt(rb.Tag), ShapeFillMode)
    End Sub

    Public Sub LoadUI()
        UpdateTools()
        UpdateZoomButtonStates()

        NumSize.Value = BrushSize
        Chk_OpacitySync.Checked = True
        NumOpacity2.Enabled = False
        If opacitySlider2 IsNot Nothing Then opacitySlider2.Enabled = False
        NumOpacity2.Value = NumOpacity1.Value

        ShowGridToolStripButton.Checked = ShowGrid
        ShowLastFrameAsBackground = rememberedShowLastFrame
        ShowLastFrameBackgroundToolStripMenuItem.Checked = ShowLastFrameAsBackground
        ShowPreviewToolStripButton.Checked = GB_Preview.Visible
        UpdateClipboardButtons()
    End Sub

    Private Sub UpdateClipboardButtons()
        Dim hasSelection As Boolean = (SelectionPath.PointCount > 0 OrElse floatingBuffer IsNot Nothing) AndAlso ActiveText Is Nothing
        CopyToolStripButton.Enabled = hasSelection
        CutToolStripButton.Enabled = hasSelection
        Try
            PasteToolStripButton.Enabled = Clipboard.ContainsImage() OrElse Clipboard.ContainsData("PNG")
        Catch
            PasteToolStripButton.Enabled = False
        End Try
    End Sub

    Private Sub Form1_Activated(sender As Object, e As EventArgs) Handles MyBase.Activated
        UpdateClipboardButtons()
    End Sub

    Private Sub CopyToolStripButton_Click(sender As Object, e As EventArgs) Handles CopyToolStripButton.Click
        CopySelection()
    End Sub

    Private Sub CutToolStripButton_Click(sender As Object, e As EventArgs) Handles CutToolStripButton.Click
        CutSelection()
    End Sub

    Private Sub PasteToolStripButton_Click(sender As Object, e As EventArgs) Handles PasteToolStripButton.Click
        PasteFromClipboard()
    End Sub

    Public Sub LoadIcons()
        ConfirmToolStripButton.Image = StockIcons.GetIconFromLib("shell32.dll", 300)

        SecondFrameToolStripButton.Image = StockIcons.GetIconFromLib("imageres.dll", 284)
        NextFrameToolStripButton.Image = StockIcons.GetIconFromLib("imageres.dll", 285)

        NewToolStripButton.Image = StockIcons.GetIconFromLib("shell32.dll", 0)
        OpenToolStripButton.Image = StockIcons.GetIconFromLib("shell32.dll", 266)
        AddImageToolStripButton.Image = StockIcons.GetIconFromLib("shell32.dll", 205)
        SaveToolStripButton.Image = StockIcons.GetIconFromLib("shell32.dll", 258)

        BackToolStripSplitButton.Image = StockIcons.GetIconFromLib("shell32.dll", 295, flipHorizontal:=False)
        FowardToolStripSplitButton.Image = StockIcons.GetIconFromLib("shell32.dll", 295, flipHorizontal:=True)

        CutToolStripButton.Image = StockIcons.GetIconFromLib("shell32.dll", 259)
        CopyToolStripButton.Image = StockIcons.GetIconFromLib("shell32.dll", 134)
        PasteToolStripButton.Image = StockIcons.GetIconFromLib("shell32.dll", 260)

        ShowGridToolStripButton.Image = StockIcons.GetIconFromLib("shell32.dll", 95)
        ShowPreviewToolStripButton.Image = StockIcons.GetIconFromLib("shell32.dll", 93)

    End Sub

    Public Sub UpdateTools()
        Dim gbSize As Boolean = False

        Dim gbSel As Boolean = False
        Dim gbTol As Boolean = False
        Dim gbHar As Boolean = False
        Dim gbShape As Boolean = False
        Dim gbLine As Boolean = False
        Dim gbFont As Boolean = False

        ' Should GB_Size be enabled or not?
        Select Case CurrentTool
            Case ToolType.ColorPicker, ToolType.SelectLasso, ToolType.SelectMagicWand, ToolType.SelectRect, ToolType.Fill, ToolType.ReplaceColor
                gbSize = False
            Case Else
                gbSize = True
        End Select

        GB_Size.Enabled = gbSize

        ' Other tools logic
        Select Case CurrentTool
            Case ToolType.Fill, ToolType.ReplaceColor
                gbTol = True
            Case ToolType.GradientBrush, ToolType.GradientRay, ToolType.SprayPaint
                gbHar = True
            Case ToolType.Triangle, ToolType.Star, ToolType.Rectangle, ToolType.Hexagon, ToolType.Ellipse
                gbShape = True
            Case ToolType.Text
                gbFont = True
            Case ToolType.Line, ToolType.Curve
                gbLine = True
            Case ToolType.SelectBrush, ToolType.SelectLasso, ToolType.SelectMagicWand, ToolType.SelectRect
                gbSel = True
        End Select

        GB_Tolerance.Visible = gbTol
        GB_Selection.Visible = gbSel
        GB_Hardness.Visible = gbHar
        GB_Shape.Visible = gbShape
        NumRoundness.Visible = CurrentTool = ToolType.Rectangle
        LblRoundness.Visible = NumRoundness.Visible
        If roundnessSlider IsNot Nothing Then roundnessSlider.Visible = NumRoundness.Visible
        GB_Font.Visible = gbFont
        GB_Line.Visible = gbLine
    End Sub

    ' A pasted/added image creates a floating selection. Switch to the rectangle
    ' selection tool so the tool state matches what is on screen (and so the
    ' Selection group with the angle control stays visible).
    Private Sub ActivateSelectionRectTool()
        CurrentTool = ToolType.SelectRect
        If ComboBox1 IsNot Nothing AndAlso ComboBox1.SelectedIndex <> CInt(ToolType.SelectRect) Then
            ComboBox1.SelectedIndex = CInt(ToolType.SelectRect)
        End If
        UpdateTools()
    End Sub

    ' Safe public access to the active tool (also keeps the tool combo in sync).
    Public Sub SetSelectTool(tool As ToolType)
        If Not [Enum].IsDefined(GetType(ToolType), tool) Then Return

        CurrentTool = tool

        If ComboBox1 IsNot Nothing Then
            For i As Integer = 0 To ComboBox1.Items.Count - 1
                If ComboBox1.Items(i).ToString() = tool.ToString() Then
                    If ComboBox1.SelectedIndex <> i Then ComboBox1.SelectedIndex = i
                    Exit For
                End If
            Next
        End If

        UpdateTools()
        If picCanvas IsNot Nothing Then picCanvas.Invalidate()
    End Sub

    Public Function GetSelectTool() As ToolType
        Return CurrentTool
    End Function

    ' Ctrl+A: select the whole image so Delete clears everything at once.
    Public Sub SelectAll()
        If canvasBitmap Is Nothing Then Return

        SelectionPath.Reset()
        SelectionPath.AddRectangle(New Rectangle(0, 0, canvasBitmap.Width, canvasBitmap.Height))
        ActivateSelectionRectTool()
        UpdateClipboardButtons()
        picCanvas.Invalidate()
    End Sub

    Private Function IsCanvasEmpty(bmp As Bitmap) As Boolean
        If bmp Is Nothing Then Return True

        Dim rect As New Rectangle(0, 0, bmp.Width, bmp.Height)
        Dim bmpData As BitmapData = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb)

        Try
            Dim bytesCount As Integer = Math.Abs(bmpData.Stride) * bmp.Height
            Dim pixelData(bytesCount - 1) As Byte

            Marshal.Copy(bmpData.Scan0, pixelData, 0, bytesCount)

            ' Kontrola po 4 bytech (ARGB) - stačí kontrolovat Alpha kanál (index + 3), případně kompletní 32bit hodnotu
            For i As Integer = 0 To pixelData.Length - 1 Step 4
                If pixelData(i) <> 0 OrElse pixelData(i + 1) <> 0 OrElse pixelData(i + 2) <> 0 OrElse pixelData(i + 3) <> 0 Then
                    Return False
                End If
            Next

            Return True
        Finally
            bmp.UnlockBits(bmpData)
        End Try
    End Function

    Private Sub antsTimer_Tick(sender As Object, e As EventArgs) Handles antsTimer.Tick
        If isBusy Then Return
        If SelectionPath.PointCount > 0 OrElse ActiveText IsNot Nothing OrElse floatingBuffer IsNot Nothing Then
            dashOffset += 1.0F
            If dashOffset > 100.0F Then dashOffset = 0.0F

            Dim bounds As Rectangle = If(floatingBuffer IsNot Nothing, floatingBounds, If(SelectionPath.PointCount > 0, Rectangle.Round(SelectionPath.GetBounds()), Rectangle.Empty))
            If Not bounds.IsEmpty Then
                Dim screenRect As Rectangle = CanvasToScreenRect(bounds)
                screenRect.Inflate(18, 40) ' room for corner handles and the rotation handle
                screenRect.Intersect(picCanvas.ClientRectangle)
                If screenRect.Width > 0 AndAlso screenRect.Height > 0 Then
                    picCanvas.Invalidate(screenRect)
                End If
            Else
                picCanvas.Invalidate()
            End If
        End If
    End Sub

    Private Sub ResetAngleControl()
        selectionAngle = 0.0F
        selectionSourceSize = Size.Empty
        If NumAngle IsNot Nothing Then
            isUpdatingAngleControl = True
            NumAngle.Value = 0
            isUpdatingAngleControl = False
        End If
    End Sub

    Public Sub CommitFloatingBuffer()
        If floatingBuffer Is Nothing Then Return

        Dim state As GraphicsState = gCanvas.Save()
        gCanvas.CompositingMode = If(IsReplaceMode, CompositingMode.SourceCopy, CompositingMode.SourceOver)
        gCanvas.InterpolationMode = InterpolationMode.NearestNeighbor
        gCanvas.PixelOffsetMode = PixelOffsetMode.Half

        gCanvas.DrawImage(floatingBuffer, floatingBounds)
        gCanvas.Restore(state)

        floatingBuffer.Dispose()
        floatingBuffer = Nothing

        If originalFloatingBuffer IsNot Nothing Then
            originalFloatingBuffer.Dispose()
            originalFloatingBuffer = Nothing
        End If

        ResetAngleControl()
        isModified = True

        ' Lifting the selection stored a "cut" state. Drop it so this commit becomes
        ' one undo step (before move -> after move) instead of two.
        If floatingHistoryIndex >= 0 AndAlso floatingHistoryIndex = historyIndex AndAlso floatingHistoryIndex < historyList.Count Then
            historyBytes -= historyList(floatingHistoryIndex).ByteCost
            historyList(floatingHistoryIndex).Dispose()
            historyList.RemoveAt(floatingHistoryIndex)
            historyIndex -= 1
        End If
        floatingHistoryIndex = -1

        SaveUndoState("Commit Selection")
        UpdateClipboardButtons()
        picCanvas.Invalidate()
    End Sub

    Public Sub SaveUndoState(Optional actionName As String = "Action")
        If canvasBitmap Is Nothing Then Return

        For i As Integer = historyList.Count - 1 To historyIndex + 1 Step -1
            historyList(i).Dispose()
            historyList.RemoveAt(i)
        Next

        Dim item As HistoryItem = Nothing
        If strokeCaptureActive AndAlso Not strokeDirtyRect.IsEmpty Then
            Dim changes As List(Of TileChange) = BuildTileChanges(strokeBeforeBitmap, canvasBitmap, strokeDirtyRect)
            If changes.Count > 0 Then item = New HistoryItem(changes, actionName, canvasBitmap)
        End If
        If item Is Nothing Then item = New HistoryItem(canvasBitmap, actionName)

        historyList.Add(item)
        historyIndex = historyList.Count - 1
        historyBytes += item.ByteCost
        ResetStrokeTracking()

        While (historyList.Count > MaxUndoSteps OrElse historyBytes > MaxHistoryBytes) AndAlso historyList.Count > 1
            historyBytes -= historyList(0).ByteCost
            historyList(0).Dispose()
            historyList.RemoveAt(0)
            historyIndex -= 1
        End While

        If Not String.IsNullOrEmpty(CurrentLoadedImage) AndAlso frameHistoryStore.ContainsKey(CurrentLoadedImage) Then
            frameHistoryStore(CurrentLoadedImage).Dirty = True
        End If

        isModified = True
        UpdateUndoRedoDropDowns()
    End Sub

    ' Rebuild the wanted state from the nearest full snapshot and replay deltas
    ' forward. Walking backward and applying the current item's "Before" only
    ' works for deltas - a full snapshot's Before is the *previous* state, which
    ' we don't store, so undoing over one used to remove the wrong action.
    Private Sub RestoreHistoryState(target As Integer)
        If historyList.Count = 0 OrElse target < 0 OrElse target >= historyList.Count Then Return
        If target = historyIndex Then Return

        If target = historyIndex - 1 AndAlso historyIndex >= 0 AndAlso historyList(historyIndex).State Is Nothing Then
            ApplyChangesToCanvas(historyList(historyIndex).Changes, True)
            historyIndex = target
            Return
        End If

        If target = historyIndex + 1 AndAlso target < historyList.Count Then
            Dim nextItem As HistoryItem = historyList(target)
            If nextItem.State IsNot Nothing Then
                canvasBitmap.Dispose()
                canvasBitmap = DirectCast(nextItem.State.Clone(), Bitmap)
            Else
                ApplyChangesToCanvas(nextItem.Changes, False)
            End If
            historyIndex = target
            Return
        End If

        Dim base As Integer = -1
        For i As Integer = target To 0 Step -1
            If historyList(i).State IsNot Nothing Then
                base = i
                Exit For
            End If
        Next
        If base < 0 Then base = 0

        Dim baseItem As HistoryItem = historyList(base)
        If baseItem.State IsNot Nothing Then
            canvasBitmap.Dispose()
            canvasBitmap = DirectCast(baseItem.State.Clone(), Bitmap)
        End If

        For i As Integer = base + 1 To target
            Dim item As HistoryItem = historyList(i)
            If item.State IsNot Nothing Then
                canvasBitmap.Dispose()
                canvasBitmap = DirectCast(item.State.Clone(), Bitmap)
            Else
                ApplyChangesToCanvas(item.Changes, False)
            End If
        Next

        historyIndex = target
    End Sub

    Public Sub JumpToHistoryIndex(targetIndex As Integer)
        If isBusy OrElse targetIndex < 0 OrElse targetIndex >= historyList.Count Then Return

        If floatingBuffer IsNot Nothing Then
            floatingBuffer.Dispose()
            floatingBuffer = Nothing
        End If
        If originalFloatingBuffer IsNot Nothing Then
            originalFloatingBuffer.Dispose()
            originalFloatingBuffer = Nothing
        End If
        floatingHistoryIndex = -1
        curveLineHistoryIndex = -1
        triangleLineHistoryIndex = -1

        ActiveText = Nothing
        curveState = 0
        triangleState = 0
        isDrawing = False
        isMovingSelection = False
        isResizingSelection = False
        isRotatingSelection = False
        ResetStrokeTracking()

        RestoreHistoryState(targetIndex)
        SelectionPath.Reset()

        RecreateGraphicsContext()
        UpdateUndoRedoDropDowns()
        UpdateClipboardButtons()
        picCanvas.Invalidate()
    End Sub

    Public Sub Undo()
        If isBusy Then Return
        If historyIndex > 0 Then
            JumpToHistoryIndex(historyIndex - 1)
        End If
    End Sub

    Public Sub Redo()
        If isBusy Then Return
        If historyIndex < historyList.Count - 1 Then
            JumpToHistoryIndex(historyIndex + 1)
        End If
    End Sub

    Public Sub ClearHistory()
        If historyList.Count = 0 Then Return

        Dim currentItem As HistoryItem = historyList(historyIndex)
        For i As Integer = 0 To historyList.Count - 1
            If i <> historyIndex Then
                historyList(i).Dispose()
            End If
        Next

        historyList.Clear()
        historyList.Add(currentItem)
        historyIndex = 0
        historyBytes = currentItem.ByteCost
        If Not String.IsNullOrEmpty(CurrentLoadedImage) AndAlso frameHistoryStore.ContainsKey(CurrentLoadedImage) Then
            frameHistoryStore(CurrentLoadedImage).Dirty = True
        End If
        ResetStrokeTracking()
        floatingHistoryIndex = -1
        curveLineHistoryIndex = -1
        triangleLineHistoryIndex = -1

        UpdateUndoRedoDropDowns()
        UpdateClipboardButtons()
    End Sub

    Public Sub UpdateUndoRedoDropDowns()
        If historyList Is Nothing Then Return

        If historyIndex >= historyList.Count Then historyIndex = historyList.Count - 1
        If historyIndex < -1 Then historyIndex = -1

        Dim undoBtn As ToolStripSplitButton = TryCast(BackToolStripSplitButton, ToolStripSplitButton)
        If undoBtn Is Nothing Then undoBtn = btnUndo

        Dim redoBtn As ToolStripSplitButton = TryCast(FowardToolStripSplitButton, ToolStripSplitButton)
        If redoBtn Is Nothing Then redoBtn = btnRedo

        If undoBtn IsNot Nothing Then
            undoBtn.Enabled = (historyIndex > 0)
            undoBtn.DropDownItems.Clear()
            For i As Integer = historyIndex To 1 Step -1
                If i < 0 OrElse i >= historyList.Count Then Continue For
                Dim idx As Integer = i - 1
                Dim item As HistoryItem = historyList(i)
                Dim menuItem As New ToolStripMenuItem($"{item.ActionName}", item.Thumbnail)
                AddHandler menuItem.Click, Sub(s, e) JumpToHistoryIndex(idx)
                undoBtn.DropDownItems.Add(menuItem)
            Next

            If historyList.Count > 1 AndAlso historyIndex > 0 Then
                undoBtn.DropDownItems.Add(New ToolStripSeparator())
                Dim clearItem As New ToolStripMenuItem("Clear History", Nothing, Sub(s, e) ClearHistory())
                undoBtn.DropDownItems.Add(clearItem)
            End If
        End If

        If redoBtn IsNot Nothing Then
            redoBtn.Enabled = (historyIndex < historyList.Count - 1)
            redoBtn.DropDownItems.Clear()
            For i As Integer = historyIndex + 1 To historyList.Count - 1
                Dim idx As Integer = i
                Dim item As HistoryItem = historyList(i)
                Dim menuItem As New ToolStripMenuItem($"{item.ActionName}", item.Thumbnail)
                AddHandler menuItem.Click, Sub(s, e) JumpToHistoryIndex(idx)
                redoBtn.DropDownItems.Add(menuItem)
            Next
        End If
    End Sub

    Private Sub RecreateGraphicsContext()
        If gCanvas IsNot Nothing Then gCanvas.Dispose()
        gCanvas = Graphics.FromImage(canvasBitmap)
        gCanvas.InterpolationMode = InterpolationMode.NearestNeighbor
        gCanvas.PixelOffsetMode = PixelOffsetMode.Half
        UpdateResolutionStatus()
    End Sub

    Public Function SaveImageFile(Optional saveAs As Boolean = False) As Boolean
        If isBusy Then Return False
        If saveAs OrElse String.IsNullOrEmpty(currentFilePath) Then
            Using sfd As New SaveFileDialog()
                sfd.Filter = "PNG Image (*.png)|*.png|Bitmap Image (*.bmp)|*.bmp|JPEG Image (*.jpg)|*.jpg"
                sfd.DefaultExt = "png"
                If sfd.ShowDialog() = DialogResult.OK Then
                    currentFilePath = sfd.FileName
                Else
                    Return False
                End If
            End Using
        End If

        Dim fmt As ImageFormat = ImageFormat.Png
        Select Case Path.GetExtension(currentFilePath).ToLower()
            Case ".bmp"
                fmt = ImageFormat.Bmp
            Case ".jpg", ".jpeg"
                fmt = ImageFormat.Jpeg
        End Select

        BeginBusy("Please Wait... Saving File")
        Dim saved As Boolean = False
        Try
            CommitFloatingBuffer()
            If ActiveText IsNot Nothing Then
                CommitActiveTextToCanvas()
            End If

            Try
                canvasBitmap.Save(currentFilePath, fmt)
                saved = True
            Catch ex As ExternalException
                saved = SaveAsAfterFailure(fmt, ex)
            Catch ex As IOException
                saved = SaveAsAfterFailure(fmt, ex)
            Catch ex As UnauthorizedAccessException
                saved = SaveAsAfterFailure(fmt, ex)
            End Try

            If saved Then isModified = False
        Finally
            EndBusy()
        End Try
        Return saved
    End Function

    ' A frame loaded from ProjectForm/PreviewForm can still be held open by the
    ' owning window, so overwriting it raises a GDI+ ExternalException. Offer a
    ' different path instead of failing with an unhandled error.
    Private Function SaveAsAfterFailure(fmt As ImageFormat, sourceEx As Exception) As Boolean
        MsgBox("Could not save over """ & currentFilePath & """." & Environment.NewLine &
               sourceEx.Message & Environment.NewLine &
               "Choose another location to save a copy instead.",
               MsgBoxStyle.Exclamation, "Save failed")

        Using sfd As New SaveFileDialog()
            sfd.Filter = "PNG Image (*.png)|*.png|Bitmap Image (*.bmp)|*.bmp|JPEG Image (*.jpg)|*.jpg"
            sfd.DefaultExt = "png"
            sfd.FileName = Path.GetFileName(currentFilePath)

            If sfd.ShowDialog() = DialogResult.OK Then
                Dim targetFmt As ImageFormat = fmt
                Select Case Path.GetExtension(sfd.FileName).ToLower()
                    Case ".bmp"
                        targetFmt = ImageFormat.Bmp
                    Case ".jpg", ".jpeg"
                        targetFmt = ImageFormat.Jpeg
                End Select

                Try
                    canvasBitmap.Save(sfd.FileName, targetFmt)
                    currentFilePath = sfd.FileName
                    CurrentLoadedImage = sfd.FileName
                    Return True
                Catch ex As Exception
                    MsgBox("Save failed: " & ex.Message, MsgBoxStyle.Critical, "Save failed")
                End Try
            End If
        End Using

        Return False
    End Function

    Public Sub OpenImageFile(Optional path As String = "")
        If isBusy Then Return
        If isModified Then
            Dim res As DialogResult = MessageBox.Show("Do you want to save changes to the current image?", "Unsaved Changes", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question)
            If res = DialogResult.Yes Then
                If Not SaveImageFile() Then Return
            ElseIf res = DialogResult.Cancel Then
                Return
            End If
        End If

        If path = "" Then
            ' Open file dialog
            Using ofd As New OpenFileDialog()
                ofd.Filter = "Image Files|*.png;*.bmp;*.jpg;*.jpeg;*.gif|All Files|*.*"
                If ofd.ShowDialog() = DialogResult.OK Then
                    BeginBusy("Please Wait... Opening File")
                    Try
                        Using loadedImg As Image = Image.FromFile(ofd.FileName)
                            InitCanvas(loadedImg.Width, loadedImg.Height)
                            gCanvas.CompositingMode = CompositingMode.SourceCopy
                            gCanvas.DrawImage(loadedImg, 0, 0, loadedImg.Width, loadedImg.Height)
                        End Using
                        currentFilePath = ofd.FileName
                        ' InitCanvas leaves an empty "New Canvas" snapshot as the only
                        ' history entry. Capture the loaded image before ClearHistory,
                        ' otherwise Undo restores that empty canvas and wipes the image.
                        SaveUndoState("Open Image")
                        picCanvas.Invalidate()
                    Finally
                        ClearHistory()
                        isModified = False
                        EndBusy()
                    End Try
                End If
            End Using
        Else ' Custom opening

            BeginBusy("Please Wait... Opening File")
            Try
                Using loadedImg As Image = Image.FromFile(path)
                    InitCanvas(loadedImg.Width, loadedImg.Height)
                    gCanvas.CompositingMode = CompositingMode.SourceCopy
                    gCanvas.DrawImage(loadedImg, 0, 0, loadedImg.Width, loadedImg.Height)
                End Using
                currentFilePath = path
                SaveUndoState("Open Image")
                picCanvas.Invalidate()
            Finally
                ClearHistory()
                isModified = False
                EndBusy()
            End Try
        End If

        UpdateFormTitle()
    End Sub

    ' Keeps the current canvas and its undo/redo stack under the frame's path.
    Private Sub SaveCurrentFrameState(Optional detach As Boolean = True)
        If String.IsNullOrEmpty(CurrentLoadedImage) OrElse canvasBitmap Is Nothing Then Return

        Dim state As FrameHistoryState = Nothing
        If frameHistoryStore.TryGetValue(CurrentLoadedImage, state) Then
            If state.Canvas IsNot Nothing Then state.Canvas.Dispose()
        Else
            state = New FrameHistoryState()
            frameHistoryStore(CurrentLoadedImage) = state
        End If

        ' Store a separate list object. Sharing the live list meant that
        ' InitCanvas/Undo on the next frame disposed or overwrote this frame's
        ' history items (and left historyIndex pointing past the new list).
        Dim snapshot As New List(Of HistoryItem)()
        If historyList IsNot Nothing Then snapshot.AddRange(historyList)

        state.History = snapshot
        state.Index = historyIndex
        state.Bytes = historyBytes
        state.Canvas = DirectCast(canvasBitmap.Clone(), Bitmap)
        state.StagedStamp = ProjectForm.GetStagedFrameStamp(CurrentLoadedImage)

        If lastEditedCanvas IsNot Nothing Then lastEditedCanvas.Dispose()
        lastEditedCanvas = DirectCast(canvasBitmap.Clone(), Bitmap)
        lastEditedPath = CurrentLoadedImage

        If detach Then
            historyList = New List(Of HistoryItem)()
            historyIndex = -1
            historyBytes = 0
        End If
    End Sub

    Private Sub UpdateFormTitle()
        If CurrentLoadedSprite IsNot Nothing AndAlso CurrentLoadedSprite.Frames IsNot Nothing AndAlso CurrentLoadedSprite.Frames.Count > 0 Then
            Dim frameName As String = ""
            If currentFrameIndex >= 0 AndAlso currentFrameIndex < CurrentLoadedSprite.Frames.Count Then
                frameName = Path.GetFileName(CurrentLoadedSprite.Frames(currentFrameIndex))
            End If
            Me.Text = frameName & " [" & (currentFrameIndex + 1).ToString() & "/" &
                      CurrentLoadedSprite.Frames.Count.ToString() & "]"
        ElseIf Not String.IsNullOrEmpty(currentFilePath) Then
            Me.Text = Path.GetFileName(currentFilePath)
        End If
    End Sub

    ' Loads a frame into the existing view. Zoom and pan are kept exactly as
    ' the user set them, even when the next frame has a different resolution.
    Private Sub LoadFrameIntoCanvas(framePath As String, frameImage As Image)
        Dim savedZoom As Single = zoomFactor
        Dim savedPan As PointF = panOffset

        If canvasBitmap Is Nothing OrElse canvasBitmap.Width <> frameImage.Width OrElse canvasBitmap.Height <> frameImage.Height Then
            InitCanvas(frameImage.Width, frameImage.Height)
            zoomFactor = savedZoom
            panOffset = savedPan
            ClampPanOffset()
            UpdateScrollbars()
            UpdateZoomButtonStates()
        Else
            gCanvas.CompositingMode = CompositingMode.SourceCopy
            gCanvas.Clear(Color.Transparent)
        End If

        gCanvas.CompositingMode = CompositingMode.SourceCopy
        gCanvas.DrawImage(frameImage, 0, 0, frameImage.Width, frameImage.Height)

        currentFilePath = framePath
        SaveUndoState("Open Frame")
        ClearHistory()
        UpdateFormTitle()
        picCanvas.Invalidate()
    End Sub

    ' Restores a frame's own history, or opens it from disk the first time.
    Private Sub ClearFrameSelection()
        SelectionPath.Reset()
        ActiveText = Nothing
        floatingHistoryIndex = -1
        UpdateClipboardButtons()
        picCanvas.Invalidate()
    End Sub

    Private Sub LoadFrameStateForCurrent()
        ClearLastFrameCache()
        ClearFrameSelection()
        If CurrentLoadedSprite Is Nothing OrElse CurrentLoadedSprite.Frames Is Nothing OrElse CurrentLoadedSprite.Frames.Count = 0 Then
            UpdateFrameButtons()
            Return
        End If
        If currentFrameIndex < 0 OrElse currentFrameIndex >= CurrentLoadedSprite.Frames.Count Then
            UpdateFrameButtons()
            Return
        End If

        Dim framePath As String = CurrentLoadedSprite.Frames(currentFrameIndex)
        CurrentLoadedImage = framePath

        ' A staged frame always wins over the file on disk, even when a file
        ' with the same name still exists from before the insert/add.
        Dim staged As Bitmap = Nothing
        Dim stamp As Long = -1
        Dim isStaged As Boolean = ProjectForm.GetStagedFrame(framePath, staged, stamp)

        Dim state As FrameHistoryState = Nothing
        Dim useState As Boolean = False
        If frameHistoryStore.TryGetValue(framePath, state) AndAlso state.History IsNot Nothing AndAlso state.Canvas IsNot Nothing Then
            useState = (Not isStaged) OrElse (state.StagedStamp = stamp)
        End If

        If useState Then
            historyList = state.History
            historyIndex = Math.Max(-1, Math.Min(state.Index, historyList.Count - 1))
            historyBytes = state.Bytes

            If canvasBitmap IsNot Nothing Then canvasBitmap.Dispose()
            canvasBitmap = DirectCast(state.Canvas.Clone(), Bitmap)
            currentFilePath = framePath
            RecreateGraphicsContext()
            UpdateResolutionStatus()
            isModified = False
            UpdateUndoRedoDropDowns()
            UpdateFormTitle()
            picCanvas.Invalidate()
        Else
            isModified = False

            If isStaged AndAlso staged IsNot Nothing Then
                LoadFrameIntoCanvas(framePath, staged)
                staged.Dispose()
            Else
                If staged IsNot Nothing Then staged.Dispose()

                Dim diskImage As Bitmap = ImagePreviewHelpers.LoadBitmapUnlocked(framePath)
                If diskImage IsNot Nothing Then
                    LoadFrameIntoCanvas(framePath, diskImage)
                    diskImage.Dispose()
                Else
                    OpenImageFile(framePath)
                End If
            End If

            ' Keep the freshly created history live as well as stored, so the
            ' first edit doesn't replace the initial snapshot on Confirm.
            SaveCurrentFrameState(False)
        End If

        UpdateFrameButtons()
    End Sub

    Private Sub MoveToFrame(direction As Integer)
        If CurrentLoadedSprite Is Nothing OrElse CurrentLoadedSprite.Frames Is Nothing Then Return
        If CurrentLoadedSprite.Frames.Count = 0 Then Return

        Dim count As Integer = CurrentLoadedSprite.Frames.Count
        Dim target As Integer = (currentFrameIndex + direction + count) Mod count
        If target = currentFrameIndex Then Return

        CommitFloatingBuffer()
        If ActiveText IsNot Nothing Then CommitActiveTextToCanvas()
        SaveCurrentFrameState()

        currentFrameIndex = target
        LoadFrameStateForCurrent()
    End Sub

    Private Sub UpdateFrameButtons()
        ' With a single frame there is nothing to switch to.
        Dim hasSprite As Boolean = (CurrentLoadedSprite IsNot Nothing AndAlso
                                    CurrentLoadedSprite.Frames IsNot Nothing AndAlso
                                    CurrentLoadedSprite.Frames.Count > 1)

        SecondFrameToolStripButton.Enabled = hasSprite
        NextFrameToolStripButton.Enabled = hasSprite
    End Sub

    Private Sub ClearLastFrameCache()
        If lastFramePreviewBitmap IsNot Nothing Then lastFramePreviewBitmap.Dispose()
        lastFramePreviewBitmap = Nothing
        lastFramePreviewPath = ""
        lastFramePreviewStamp = -1
    End Sub

    ' Frame 1 has no previous frame. Staged edits win over this session's
    ' saved canvas, which in turn wins over the file on disk.
    Private Function GetPreviousFrameBitmap() As Bitmap
        If CurrentLoadedSprite Is Nothing OrElse CurrentLoadedSprite.Frames Is Nothing Then Return Nothing
        If currentFrameIndex <= 0 OrElse currentFrameIndex >= CurrentLoadedSprite.Frames.Count Then Return Nothing

        Dim framePath As String = CurrentLoadedSprite.Frames(currentFrameIndex - 1)
        If String.IsNullOrEmpty(framePath) Then Return Nothing

        Dim stamp As Long = ProjectForm.GetStagedFrameStamp(framePath)
        If lastFramePreviewBitmap IsNot Nothing AndAlso lastFramePreviewPath = framePath AndAlso lastFramePreviewStamp = stamp Then
            Return lastFramePreviewBitmap
        End If

        ClearLastFrameCache()

        ' Prefer the canvas as the user last left it, even before any save.
        If lastEditedCanvas IsNot Nothing AndAlso Not String.IsNullOrEmpty(lastEditedPath) AndAlso
           String.Equals(lastEditedPath, framePath, StringComparison.OrdinalIgnoreCase) Then
            lastFramePreviewBitmap = DirectCast(lastEditedCanvas.Clone(), Bitmap)
            lastFramePreviewPath = framePath
            lastFramePreviewStamp = stamp
            Return lastFramePreviewBitmap
        End If

        Dim staged As Bitmap = Nothing
        Dim stagedStamp As Long = -1
        Dim image As Bitmap = Nothing
        If ProjectForm.GetStagedFrame(framePath, staged, stagedStamp) Then
            image = staged
            stamp = stagedStamp
        Else
            Dim state As FrameHistoryState = Nothing
            If frameHistoryStore.TryGetValue(framePath, state) AndAlso state.Canvas IsNot Nothing Then
                image = DirectCast(state.Canvas.Clone(), Bitmap)
            Else
                image = ImagePreviewHelpers.LoadBitmapUnlocked(framePath)
            End If
        End If

        If image IsNot Nothing Then
            lastFramePreviewBitmap = image
            lastFramePreviewPath = framePath
            lastFramePreviewStamp = stamp
        End If
        Return lastFramePreviewBitmap
    End Function

    ' Drawn right after the checkerboard, before the current frame, in screen
    ' coordinates so both frames line up exactly at any zoom or pan offset.
    Private Sub DrawPreviousFrameBackground(g As Graphics, left As Integer, top As Integer,
                                            right As Integer, bottom As Integer,
                                            renderPanX As Single, renderPanY As Single)
        Dim previous As Bitmap = GetPreviousFrameBitmap()
        If previous Is Nothing Then Return

        Dim srcX As Integer = Math.Max(0, left)
        Dim srcY As Integer = Math.Max(0, top)
        Dim srcRight As Integer = Math.Min(right, previous.Width)
        Dim srcBottom As Integer = Math.Min(bottom, previous.Height)
        If srcRight <= srcX OrElse srcBottom <= srcY Then Return

        If lastFrameAttributes Is Nothing Then
            Dim matrix As New ColorMatrix()
            matrix.Matrix33 = LastFrameOpacity
            lastFrameAttributes = New ImageAttributes()
            lastFrameAttributes.SetColorMatrix(matrix, ColorMatrixFlag.Default, ColorAdjustType.Bitmap)
        End If

        Dim x1 As Single = renderPanX + srcX * zoomFactor
        Dim y1 As Single = renderPanY + srcY * zoomFactor
        Dim x2 As Single = renderPanX + srcRight * zoomFactor
        Dim y2 As Single = renderPanY + srcBottom * zoomFactor
        Dim destPoints As PointF() = {
            New PointF(x1, y1),
            New PointF(x2, y1),
            New PointF(x1, y2)
        }
        Dim src As New RectangleF(srcX, srcY, srcRight - srcX, srcBottom - srcY)
        g.DrawImage(previous, destPoints, src, GraphicsUnit.Pixel, lastFrameAttributes)
    End Sub

    ' Called when the owning ProjectForm/PreviewForm closes: the session's
    ' per-frame history is discarded and the caller returns to its own UI.
    Public Shared Sub ClearFrameHistoryStore()
        For Each state As FrameHistoryState In frameHistoryStore.Values
            If state.Canvas IsNot Nothing Then state.Canvas.Dispose()
            If state.History IsNot Nothing Then
                For Each item As HistoryItem In state.History
                    item.Dispose()
                Next
                state.History.Clear()
            End If
        Next
        frameHistoryStore.Clear()
    End Sub

    ' When frame files are renamed by ProjectForm, their stored histories move
    ' with them so undo/redo still belongs to the same frame.
    Public Shared Sub RekeyFrameHistories(mapping As Dictionary(Of String, String))
        If mapping Is Nothing OrElse mapping.Count = 0 Then Return

        Dim updated As New Dictionary(Of String, FrameHistoryState)()
        For Each kvp As KeyValuePair(Of String, FrameHistoryState) In frameHistoryStore
            Dim key As String = kvp.Key
            If mapping.ContainsKey(key) Then key = mapping(key)
            updated(key) = kvp.Value
        Next

        frameHistoryStore.Clear()
        For Each kvp As KeyValuePair(Of String, FrameHistoryState) In updated
            frameHistoryStore.Add(kvp.Key, kvp.Value)
        Next
    End Sub

    Private Function HasUnsavedFrameEdits() As Boolean
        For Each state As FrameHistoryState In frameHistoryStore.Values
            If state IsNot Nothing AndAlso state.Dirty Then Return True
        Next
        Return False
    End Function

    ' --- Shared frame-history API used by ProjectForm when a frame is selected ---

    Public Shared Function HasFrameHistory(path As String) As Boolean
        Dim state As FrameHistoryState = Nothing
        Return Not String.IsNullOrEmpty(path) AndAlso frameHistoryStore.TryGetValue(path, state) AndAlso
               state.History IsNot Nothing AndAlso state.History.Count > 0
    End Function

    Public Shared Function GetFrameHistory(path As String, ByRef index As Integer, ByRef count As Integer) As List(Of String)
        index = -1
        count = 0
        Dim names As New List(Of String)()

        If String.IsNullOrEmpty(path) Then Return names
        Dim state As FrameHistoryState = Nothing
        If Not frameHistoryStore.TryGetValue(path, state) OrElse state.History Is Nothing Then Return names

        index = state.Index
        count = state.History.Count
        For Each item As HistoryItem In state.History
            names.Add(item.ActionName)
        Next
        Return names
    End Function

    Public Shared Function GetFrameHistoryThumbnail(path As String, historyIndex As Integer) As Bitmap
        Dim state As FrameHistoryState = Nothing
        If Not frameHistoryStore.TryGetValue(path, state) OrElse state.History Is Nothing Then Return Nothing
        If historyIndex < 0 OrElse historyIndex >= state.History.Count Then Return Nothing
        If state.History(historyIndex).Thumbnail Is Nothing Then Return Nothing
        Return DirectCast(state.History(historyIndex).Thumbnail.Clone(), Bitmap)
    End Function

    Public Shared Sub MoveFrameHistory(path As String, delta As Integer)
        Dim state As FrameHistoryState = Nothing
        If Not frameHistoryStore.TryGetValue(path, state) Then Return
        JumpFrameHistoryIndex(path, state.Index + delta)
    End Sub

    Public Shared Sub JumpFrameHistoryIndex(path As String, target As Integer)
        If String.IsNullOrEmpty(path) Then Return

        Dim state As FrameHistoryState = Nothing
        If Not frameHistoryStore.TryGetValue(path, state) OrElse state.History Is Nothing Then Return
        If target < 0 OrElse target >= state.History.Count Then Return

        Dim bmp As Bitmap = BuildFrameCanvasAt(state, target)
        If bmp Is Nothing Then Return

        If state.Canvas IsNot Nothing Then state.Canvas.Dispose()
        state.Canvas = bmp
        state.Index = target
        state.Dirty = True
        SaveFrameStateToDisk(path, bmp)
    End Sub

    Public Shared Sub ClearFrameHistoryFor(path As String)
        If String.IsNullOrEmpty(path) Then Return

        Dim state As FrameHistoryState = Nothing
        If Not frameHistoryStore.TryGetValue(path, state) OrElse state.History Is Nothing Then Return
        If state.History.Count = 0 Then Return

        Dim current As HistoryItem = state.History(state.Index)
        For i As Integer = 0 To state.History.Count - 1
            If i <> state.Index Then state.History(i).Dispose()
        Next
        state.History.Clear()
        state.History.Add(current)
        state.Index = 0
    End Sub

    Private Shared Function BuildFrameCanvasAt(state As FrameHistoryState, target As Integer) As Bitmap
        Dim baseIndex As Integer = -1
        For i As Integer = target To 0 Step -1
            If state.History(i).State IsNot Nothing Then
                baseIndex = i
                Exit For
            End If
        Next

        Dim bmp As Bitmap = Nothing
        If baseIndex >= 0 Then
            bmp = DirectCast(state.History(baseIndex).State.Clone(), Bitmap)
        ElseIf state.Canvas IsNot Nothing Then
            bmp = DirectCast(state.Canvas.Clone(), Bitmap)
        Else
            Return Nothing
        End If

        For i As Integer = baseIndex + 1 To target
            ApplyChangesToBitmap(bmp, state.History(i).Changes, False)
        Next
        Return bmp
    End Function

    Public Shared Sub SaveFrameStateToDisk(framePath As String, bmp As Bitmap)
        If String.IsNullOrEmpty(framePath) OrElse bmp Is Nothing Then Return

        If ProjectForm.HasStagedFrame(framePath) Then
            ProjectForm.StageEditedFrame(framePath, bmp)
            Return
        End If
        If Not File.Exists(framePath) Then Return

        Dim fmt As ImageFormat = ImageFormat.Png
        Select Case Path.GetExtension(framePath).ToLower()
            Case ".bmp"
                fmt = ImageFormat.Bmp
            Case ".jpg", ".jpeg"
                fmt = ImageFormat.Jpeg
        End Select

        Try
            bmp.Save(framePath, fmt)
        Catch ex As Exception
            MsgBox("Could not save frame """ & framePath & """: " & ex.Message,
                   MsgBoxStyle.Exclamation, "Save failed")
        End Try
    End Sub

    ' Writes every frame that was edited in this session back to its PNG.
    Private Sub SaveAllFrameEdits(Optional recordHistory As Boolean = True)
        Dim savedAny As Boolean = False

        For Each kvp As KeyValuePair(Of String, FrameHistoryState) In frameHistoryStore
            Dim state As FrameHistoryState = kvp.Value
            If state Is Nothing OrElse Not state.Dirty OrElse state.Canvas Is Nothing Then Continue For
            If Not File.Exists(kvp.Key) AndAlso Not ProjectForm.HasStagedFrame(kvp.Key) Then Continue For

            Dim fmt As ImageFormat = ImageFormat.Png
            Select Case Path.GetExtension(kvp.Key).ToLower()
                Case ".bmp"
                    fmt = ImageFormat.Bmp
                Case ".jpg", ".jpeg"
                    fmt = ImageFormat.Jpeg
            End Select

            Try
                If ProjectForm.HasStagedFrame(kvp.Key) Then
                    ProjectForm.StageEditedFrame(kvp.Key, state.Canvas)
                    ProjectForm.CommitStagedFrame(kvp.Key)
                Else
                    state.Canvas.Save(kvp.Key, fmt)
                End If
                state.Dirty = False
                savedAny = True
            Catch ex As Exception
                MsgBox("Could not save frame """ & kvp.Key & """: " & ex.Message,
                       MsgBoxStyle.Exclamation, "Save failed")
            End Try
        Next

        If savedAny AndAlso recordHistory Then ProjectForm.RecordEditorChanges()
    End Sub

    Private Sub SecondFrameToolStripButton_Click(sender As Object, e As EventArgs) Handles SecondFrameToolStripButton.Click
        MoveToFrame(-1)
    End Sub

    Private Sub NextFrameToolStripButton_Click(sender As Object, e As EventArgs) Handles NextFrameToolStripButton.Click
        MoveToFrame(1)
    End Sub

    ' A text object follows the current primary/secondary colours while it is
    ' still being edited.
    Private Sub SyncActiveTextColors()
        If ActiveText Is Nothing Then Return

        ' Text created with the right button belongs to the secondary colour;
        ' left-button text belongs to the primary colour.
        If ActiveText.IsRightClick Then
            ActiveText.TextColor = SecondaryColor
            ActiveText.BackColor = PrimaryColor
        Else
            ActiveText.TextColor = PrimaryColor
            ActiveText.BackColor = SecondaryColor
        End If

        picCanvas.Invalidate()
    End Sub

    ' Windows' FontDialog cannot display families whose name already encodes a
    ' weight (Segoe UI Semibold, Segoe UI Black, ...). Map them to the base
    ' family plus a real FontStyle so the dialog opens with a valid selection.
    Private Function FontForDialog(source As Font) As Font
        Dim name As String = source.Name
        Dim style As FontStyle = source.Style
        Dim lower As String = name.ToLowerInvariant()
        Dim suffix As String = ""

        For Each token As String In New String() {"semibold", "semilight", "light", "black", "bold"}
            If lower.EndsWith(" " & token) Then
                Dim index As Integer = name.LastIndexOf(" "c)
                If index > 0 Then
                    suffix = token
                    name = name.Substring(0, index)
                End If
                Exit For
            End If
        Next

        If suffix = "semibold" OrElse suffix = "black" OrElse suffix = "bold" Then
            style = style Or FontStyle.Bold
        ElseIf suffix = "semilight" OrElse suffix = "light" Then
            style = style And Not FontStyle.Bold
        End If

        Try
            Return New Font(name, source.Size, style)
        Catch
            Return New Font("Arial", 16.0F, FontStyle.Regular)
        End Try
    End Function

    Public Sub SelectTextFont()
        Using fd As New FontDialog()
            Dim current As Font = If(ActiveText IsNot Nothing, ActiveText.TextFont, ActiveTextFont)

            ' Some font families (e.g. Segoe UI Semilight) are not representable
            ' by the WinForms font dialog and leave its name box empty. Give it
            ' a supported default in that case.
            If current Is Nothing OrElse String.IsNullOrWhiteSpace(current.Name) Then
                current = New Font("Arial", 16.0F, FontStyle.Regular)
            End If

            fd.Font = FontForDialog(current)

            If fd.ShowDialog() = DialogResult.OK Then
                ActiveTextFont = DirectCast(fd.Font.Clone(), Font)
                If ActiveText IsNot Nothing Then
                    ActiveText.TextFont = DirectCast(fd.Font.Clone(), Font)
                    SyncActiveTextColors()
                    UpdateActiveTextSelection()
                    picCanvas.Invalidate()
                End If
            End If
        End Using
    End Sub

    Private Sub Button1_Click(sender As Object, e As EventArgs) Handles Button1.Click
        SelectTextFont()
    End Sub

    Public Sub InsertImageAsSelection()
        If isBusy Then Return
        Using ofd As New OpenFileDialog()
            ofd.Filter = "Image Files|*.png;*.bmp;*.jpg;*.jpeg;*.gif|All Files|*.*"
            If ofd.ShowDialog() = DialogResult.OK Then
                BeginBusy("Please Wait... Loading Image")
                Try
                    CommitFloatingBuffer()
                    Using tempBmp As New Bitmap(ofd.FileName)
                        Dim pastePt As Point = ScreenToCanvas(New Point(0, 0))
                        pastePt.X = Math.Max(0, Math.Min(canvasBitmap.Width - 1, pastePt.X))
                        pastePt.Y = Math.Max(0, Math.Min(canvasBitmap.Height - 1, pastePt.Y))

                        floatingBounds = New Rectangle(pastePt.X, pastePt.Y, tempBmp.Width, tempBmp.Height)
                        If floatingBuffer IsNot Nothing Then floatingBuffer.Dispose()
                        floatingBuffer = New Bitmap(tempBmp.Width, tempBmp.Height, PixelFormat.Format32bppArgb)

                        Using g As Graphics = Graphics.FromImage(floatingBuffer)
                            g.CompositingMode = CompositingMode.SourceCopy
                            g.Clear(Color.Transparent)
                            g.InterpolationMode = InterpolationMode.NearestNeighbor
                            g.PixelOffsetMode = PixelOffsetMode.Half
                            g.DrawImage(tempBmp, 0, 0, tempBmp.Width, tempBmp.Height)
                        End Using

                        If originalFloatingBuffer IsNot Nothing Then originalFloatingBuffer.Dispose()
                        originalFloatingBuffer = DirectCast(floatingBuffer.Clone(), Bitmap)
                    End Using

                    ResetAngleControl()

                    SelectionPath.Reset()
                    SelectionPath.AddRectangle(floatingBounds)
                    ActivateSelectionRectTool()
                    picCanvas.Invalidate()
                Finally
                    EndBusy()
                End Try
            End If
        End Using
    End Sub

    Public Sub CopySelection()
        If isBusy Then Return
        Dim bmpToCopy As Bitmap = Nothing

        If floatingBuffer IsNot Nothing Then
            bmpToCopy = DirectCast(floatingBuffer.Clone(), Bitmap)
        ElseIf SelectionPath.PointCount > 0 Then
            Dim bounds As Rectangle = Rectangle.Round(SelectionPath.GetBounds())
            If bounds.Width > 0 AndAlso bounds.Height > 0 Then
                bmpToCopy = New Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb)
                Using g As Graphics = Graphics.FromImage(bmpToCopy)
                    g.CompositingMode = CompositingMode.SourceCopy
                    g.Clear(Color.Transparent)
                    g.InterpolationMode = InterpolationMode.NearestNeighbor
                    g.PixelOffsetMode = PixelOffsetMode.Half
                    g.TranslateTransform(-bounds.X, -bounds.Y)
                    g.SetClip(SelectionPath)
                    g.DrawImage(canvasBitmap, 0, 0)
                End Using
            End If
        End If

        If bmpToCopy IsNot Nothing Then
            Dim dataObj As New DataObject()
            dataObj.SetData(DataFormats.Bitmap, True, bmpToCopy)

            Using ms As New MemoryStream()
                bmpToCopy.Save(ms, ImageFormat.Png)
                dataObj.SetData("PNG", False, ms)
                Clipboard.SetDataObject(dataObj, True)
            End Using

            bmpToCopy.Dispose()
        End If
        UpdateClipboardButtons()
    End Sub

    Public Sub CutSelection()
        If isBusy Then Return
        CopySelection()
        DeleteSelection()
    End Sub

    Public Sub PasteFromClipboard()
        If isBusy Then Return
        Dim pasteBmp As Bitmap = Nothing

        If Clipboard.ContainsData("PNG") Then
            Dim ms As MemoryStream = TryCast(Clipboard.GetData("PNG"), MemoryStream)
            If ms IsNot Nothing Then
                Using img As Image = Image.FromStream(ms)
                    pasteBmp = New Bitmap(img)
                End Using
            End If
        ElseIf Clipboard.ContainsImage() Then
            Using img As Image = Clipboard.GetImage()
                If img IsNot Nothing Then
                    pasteBmp = New Bitmap(img)
                End If
            End Using
        End If

        If pasteBmp IsNot Nothing Then
            BeginBusy("Please Wait... Pasting Image")
            Try
                CommitFloatingBuffer()

                Dim pastePt As Point = ScreenToCanvas(New Point(0, 0))
                pastePt.X = Math.Max(0, Math.Min(canvasBitmap.Width - 1, pastePt.X))
                pastePt.Y = Math.Max(0, Math.Min(canvasBitmap.Height - 1, pastePt.Y))

                floatingBounds = New Rectangle(pastePt.X, pastePt.Y, pasteBmp.Width, pasteBmp.Height)

                If floatingBuffer IsNot Nothing Then floatingBuffer.Dispose()
                floatingBuffer = New Bitmap(pasteBmp.Width, pasteBmp.Height, PixelFormat.Format32bppArgb)

                Using g As Graphics = Graphics.FromImage(floatingBuffer)
                    g.CompositingMode = CompositingMode.SourceCopy
                    g.Clear(Color.Transparent)
                    g.InterpolationMode = InterpolationMode.NearestNeighbor
                    g.PixelOffsetMode = PixelOffsetMode.Half
                    g.DrawImage(pasteBmp, 0, 0, pasteBmp.Width, pasteBmp.Height)
                End Using

                If originalFloatingBuffer IsNot Nothing Then originalFloatingBuffer.Dispose()
                originalFloatingBuffer = DirectCast(floatingBuffer.Clone(), Bitmap)

                ResetAngleControl()

                SelectionPath.Reset()
                SelectionPath.AddRectangle(floatingBounds)
                ActivateSelectionRectTool()
                pasteBmp.Dispose()
                UpdateClipboardButtons()
                picCanvas.Invalidate()
            Finally
                EndBusy()
            End Try
        End If
    End Sub

    Public Sub DeleteSelection()
        If isBusy Then Return
        If ActiveText IsNot Nothing Then
            ActiveText = Nothing
            SelectionPath.Reset()
            UpdateClipboardButtons()
            picCanvas.Invalidate()
            Exit Sub
        End If

        If floatingBuffer IsNot Nothing Then
            floatingBuffer.Dispose()
            floatingBuffer = Nothing
            If originalFloatingBuffer IsNot Nothing Then
                originalFloatingBuffer.Dispose()
                originalFloatingBuffer = Nothing
            End If
            floatingHistoryIndex = -1
            ResetAngleControl()
            SelectionPath.Reset()
            UpdateClipboardButtons()
            picCanvas.Invalidate()
            Exit Sub
        End If

        If SelectionPath.PointCount > 0 Then
            Dim state As GraphicsState = gCanvas.Save()
            gCanvas.SetClip(SelectionPath)

            gCanvas.CompositingMode = CompositingMode.SourceCopy
            gCanvas.Clear(Color.Transparent)

            gCanvas.Restore(state)

            SelectionPath.Reset()
            SaveUndoState("Delete Selection")
            UpdateClipboardButtons()
            picCanvas.Invalidate()
        End If
    End Sub

    ' Handle clipboard shortcuts before WinForms can play the default beep.
    Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
        If TypeOf Me.ActiveControl Is TextBoxBase Then Return MyBase.ProcessCmdKey(msg, keyData)

        If (keyData And Keys.Control) = Keys.Control Then
            Select Case keyData And Keys.KeyCode
                Case Keys.C
                    CopySelection()
                    Return True
                Case Keys.X
                    CutSelection()
                    Return True
                Case Keys.V
                    PasteFromClipboard()
                    Return True
            End Select
        End If

        Return MyBase.ProcessCmdKey(msg, keyData)
    End Function

    Private Sub Form1_KeyDown(sender As Object, e As KeyEventArgs) Handles MyBase.KeyDown
        If isBusy Then Return
        If e.Control AndAlso e.KeyCode = Keys.A Then
            SelectAll()
            e.Handled = True
        ElseIf e.Control AndAlso e.KeyCode = Keys.S Then
            SaveImageFile(True)
            e.Handled = True
        ElseIf e.Control AndAlso e.KeyCode = Keys.Z Then
            Undo()
            e.Handled = True
        ElseIf (e.Control AndAlso e.KeyCode = Keys.Y) OrElse (e.Control AndAlso e.Shift AndAlso e.KeyCode = Keys.Z) Then
            Redo()
            e.Handled = True
        ElseIf e.Control AndAlso e.KeyCode = Keys.C Then
            CopySelection()
            e.Handled = True
        ElseIf e.Control AndAlso e.KeyCode = Keys.X Then
            CutSelection()
            e.Handled = True
        ElseIf e.Control AndAlso e.KeyCode = Keys.V Then
            PasteFromClipboard()
            e.Handled = True
        ElseIf e.KeyCode = Keys.Delete Then
            DeleteSelection()
            e.Handled = True
        End If
    End Sub

    Public Sub RecreateCheckerBrush()
        If checkerBrush IsNot Nothing Then checkerBrush.Dispose()

        Dim tileSize As Integer = CheckerSize * 2
        Dim bmp As New Bitmap(tileSize, tileSize)
        Using g As Graphics = Graphics.FromImage(bmp)
            Using b1 As New SolidBrush(CheckerColor1), b2 As New SolidBrush(CheckerColor2)
                g.FillRectangle(b1, 0, 0, tileSize, tileSize)
                g.FillRectangle(b2, 0, 0, CheckerSize, CheckerSize)
                g.FillRectangle(b2, CheckerSize, CheckerSize, CheckerSize, CheckerSize)
            End Using
        End Using
        checkerBrush = New TextureBrush(bmp)
    End Sub

    Private Sub InitCanvas(width As Integer, height As Integer)
        If floatingBuffer IsNot Nothing Then
            floatingBuffer.Dispose()
            floatingBuffer = Nothing
        End If
        If originalFloatingBuffer IsNot Nothing Then
            originalFloatingBuffer.Dispose()
            originalFloatingBuffer = Nothing
        End If
        floatingHistoryIndex = -1
        curveLineHistoryIndex = -1
        triangleLineHistoryIndex = -1

        If canvasBitmap IsNot Nothing Then canvasBitmap.Dispose()

        canvasBitmap = New Bitmap(width, height, PixelFormat.Format32bppArgb)
        RecreateGraphicsContext()

        gCanvas.CompositingMode = CompositingMode.SourceCopy
        gCanvas.Clear(Color.Transparent)

        For Each item In historyList
            item.Dispose()
        Next
        historyList.Clear()
        historyIndex = -1
        historyBytes = 0
        ResetStrokeTracking()

        Dim fitZoom As Single = Math.Min(picCanvas.ClientSize.Width / CSng(width),
                                        picCanvas.ClientSize.Height / CSng(height))
        zoomFactor = Math.Max(0.1F, Math.Min(1.0F, fitZoom))
        panOffset = New PointF(0, 0)
        currentFilePath = String.Empty
        ActiveText = Nothing
        SelectionPath.Reset()
        ResetAngleControl()
        curveState = 0
        triangleState = 0

        SaveUndoState("New Canvas")
        isModified = False ' the initial snapshot is not a user edit

        ClampPanOffset()
        UpdateScrollbars()
        UpdateZoomButtonStates()
        UpdateResolutionStatus()
        picCanvas.Invalidate()
    End Sub

    ' The view is drawn from a pan offset snapped to whole canvas pixels, so hit
    ' testing and invalidation must use the exact same origin or the cursor drifts
    ' away from the pixels by up to (zoomFactor - 1) screen pixels.
    Private Function GetRenderPanOffset() As PointF
        If ScrollByPixel Then
            Return New PointF(CSng(Math.Floor(panOffset.X / zoomFactor) * zoomFactor),
                              CSng(Math.Floor(panOffset.Y / zoomFactor) * zoomFactor))
        End If
        Return panOffset
    End Function

    Private Function ScreenToCanvas(screenPt As Point) As Point
        Dim renderPan As PointF = GetRenderPanOffset()
        Dim x As Single = (screenPt.X - renderPan.X) / zoomFactor
        Dim y As Single = (screenPt.Y - renderPan.Y) / zoomFactor

        If ScrollByPixel Then
            Return New Point(CInt(Math.Floor(x)), CInt(Math.Floor(y)))
        Else
            Return New Point(CInt(x), CInt(y))
        End If
    End Function

    ' GDI+ throws OutOfMemoryException when asked to draw a path with invalid
    ' or enormous coordinates (e.g. after extreme zoom/pan values).
    Private Function SelectionPathIsValid() As Boolean
        If SelectionPath Is Nothing OrElse SelectionPath.PointCount = 0 Then Return False

        Dim bounds As RectangleF = SelectionPath.GetBounds()
        If Single.IsNaN(bounds.X) OrElse Single.IsNaN(bounds.Y) OrElse
           Single.IsNaN(bounds.Width) OrElse Single.IsNaN(bounds.Height) Then Return False
        If Single.IsInfinity(bounds.X) OrElse Single.IsInfinity(bounds.Y) OrElse
           Single.IsInfinity(bounds.Width) OrElse Single.IsInfinity(bounds.Height) Then Return False
        If Math.Abs(bounds.X) > 1000000.0F OrElse Math.Abs(bounds.Y) > 1000000.0F OrElse
           bounds.Width > 1000000.0F OrElse bounds.Height > 1000000.0F Then Return False

        Return True
    End Function

    Private Function SelectionPenWidth() As Single
        Dim zoom As Single = zoomFactor
        If Single.IsNaN(zoom) OrElse Single.IsInfinity(zoom) OrElse zoom <= 0.01F Then zoom = 0.01F
        Dim width As Single = 1.0F / zoom
        If width > 20.0F Then width = 20.0F
        Return width
    End Function

    Private Function ClampCanvasPoint(point As Point) As Point
        If canvasBitmap Is Nothing Then Return point
        Return New Point(Math.Max(0, Math.Min(canvasBitmap.Width - 1, point.X)),
                         Math.Max(0, Math.Min(canvasBitmap.Height - 1, point.Y)))
    End Function

    Private Function CanvasToScreenRect(canvasRect As Rectangle) As Rectangle
        Dim renderPan As PointF = GetRenderPanOffset()
        Dim x1 As Single = canvasRect.X * zoomFactor + renderPan.X
        Dim y1 As Single = canvasRect.Y * zoomFactor + renderPan.Y
        Dim w As Single = canvasRect.Width * zoomFactor
        Dim h As Single = canvasRect.Height * zoomFactor
        Return Rectangle.Ceiling(New RectangleF(x1 - 2, y1 - 2, w + 4, h + 4))
    End Function

    Private Sub ResetStrokeTracking()
        strokeDirtyRect = Rectangle.Empty
        strokeCaptureActive = False
    End Sub

    ' One reusable full-size "before" bitmap per stroke keeps memory constant;
    ' only the small changed tiles are kept in the history afterwards.
    Private Sub CaptureStrokeBefore()
        If strokeBeforeBitmap Is Nothing OrElse
           strokeBeforeBitmap.Width <> canvasBitmap.Width OrElse
           strokeBeforeBitmap.Height <> canvasBitmap.Height Then
            If strokeBeforeBitmap IsNot Nothing Then strokeBeforeBitmap.Dispose()
            strokeBeforeBitmap = New Bitmap(canvasBitmap.Width, canvasBitmap.Height, PixelFormat.Format32bppArgb)
        End If

        Using g As Graphics = Graphics.FromImage(strokeBeforeBitmap)
            g.CompositingMode = CompositingMode.SourceCopy
            g.DrawImage(canvasBitmap, 0, 0)
        End Using

        strokeDirtyRect = Rectangle.Empty
        strokeCaptureActive = True
    End Sub

    Private Function BuildTileChanges(beforeBmp As Bitmap, afterBmp As Bitmap, dirty As Rectangle) As List(Of TileChange)
        Dim result As New List(Of TileChange)()
        If beforeBmp Is Nothing OrElse afterBmp Is Nothing Then Return result

        Dim rect As Rectangle = Rectangle.Intersect(dirty, New Rectangle(0, 0, canvasBitmap.Width, canvasBitmap.Height))
        If rect.Width <= 0 OrElse rect.Height <= 0 Then Return result

        Dim beforeData As BitmapData = beforeBmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb)
        Dim afterData As BitmapData = afterBmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb)

        ' Scan0 points at the first row of the locked rectangle. Copying
        ' stride * height bytes from it reads past the locked area and can
        ' cause an AccessViolationException, so copy each row explicitly into
        ' a tightly packed buffer.
        Dim rowBytes As Integer = rect.Width * 4
        Dim beforeBytes(rowBytes * rect.Height - 1) As Byte
        Dim afterBytes(rowBytes * rect.Height - 1) As Byte

        Try
            For row As Integer = 0 To rect.Height - 1
                Marshal.Copy(IntPtr.Add(beforeData.Scan0, row * beforeData.Stride), beforeBytes, row * rowBytes, rowBytes)
                Marshal.Copy(IntPtr.Add(afterData.Scan0, row * afterData.Stride), afterBytes, row * rowBytes, rowBytes)
            Next

            Dim minTX As Integer = rect.X \ HistoryTileSize
            Dim maxTX As Integer = (rect.Right - 1) \ HistoryTileSize
            Dim minTY As Integer = rect.Y \ HistoryTileSize
            Dim maxTY As Integer = (rect.Bottom - 1) \ HistoryTileSize

            For ty As Integer = minTY To maxTY
                For tx As Integer = minTX To maxTX
                    Dim tx0 As Integer = Math.Max(rect.X, tx * HistoryTileSize)
                    Dim ty0 As Integer = Math.Max(rect.Y, ty * HistoryTileSize)
                    Dim tx1 As Integer = Math.Min(rect.Right, (tx + 1) * HistoryTileSize)
                    Dim ty1 As Integer = Math.Min(rect.Bottom, (ty + 1) * HistoryTileSize)
                    Dim tw As Integer = tx1 - tx0
                    Dim th As Integer = ty1 - ty0
                    If tw <= 0 OrElse th <= 0 Then Continue For

                    Dim changed As Boolean = False
                    For y As Integer = ty0 To ty1 - 1
                        Dim rowSrc As Integer = ((y - rect.Y) * rowBytes) + ((tx0 - rect.X) * 4)
                        For x As Integer = 0 To tw * 4 - 1
                            If beforeBytes(rowSrc + x) <> afterBytes(rowSrc + x) Then
                                changed = True
                                Exit For
                            End If
                        Next
                        If changed Then Exit For
                    Next

                    If changed Then
                        Dim tb(tw * th * 4 - 1) As Byte
                        Dim ta(tw * th * 4 - 1) As Byte
                        For y As Integer = ty0 To ty1 - 1
                            Dim rowSrc As Integer = ((y - rect.Y) * rowBytes) + ((tx0 - rect.X) * 4)
                            Dim rowDst As Integer = (y - ty0) * tw * 4
                            Array.Copy(beforeBytes, rowSrc, tb, rowDst, tw * 4)
                            Array.Copy(afterBytes, rowSrc, ta, rowDst, tw * 4)
                        Next
                        result.Add(New TileChange() With {
                            .Bounds = New Rectangle(tx0, ty0, tw, th),
                            .BeforePixels = tb,
                            .AfterPixels = ta
                        })
                    End If
                Next
            Next
        Finally
            afterBmp.UnlockBits(afterData)
            beforeBmp.UnlockBits(beforeData)
        End Try

        Return result
    End Function

    Private Sub ApplyChangesToCanvas(changes As List(Of TileChange), useBefore As Boolean)
        ApplyChangesToBitmap(canvasBitmap, changes, useBefore)
    End Sub

    Public Shared Sub ApplyChangesToBitmap(target As Bitmap, changes As List(Of TileChange), useBefore As Boolean)
        If target Is Nothing OrElse changes Is Nothing Then Return
        For Each ch As TileChange In changes
            Dim r As Rectangle = ch.Bounds
            If r.Width <= 0 OrElse r.Height <= 0 Then Continue For
            If r.Right > target.Width OrElse r.Bottom > target.Height Then Continue For
            Dim data As BitmapData = target.LockBits(r, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb)
            Try
                Dim bytes As Byte() = If(useBefore, ch.BeforePixels, ch.AfterPixels)
                Dim rowBytes As Integer = r.Width * 4
                For y As Integer = 0 To r.Height - 1
                    Marshal.Copy(bytes, y * rowBytes, IntPtr.Add(data.Scan0, y * data.Stride), rowBytes)
                Next
            Finally
                target.UnlockBits(data)
            End Try
        Next
    End Sub

    Private Sub InvalidateCanvasRect(canvasRect As Rectangle)
        If isDrawing Then
            If Not strokeCaptureActive Then CaptureStrokeBefore()
            If strokeDirtyRect.IsEmpty Then
                strokeDirtyRect = canvasRect
            Else
                strokeDirtyRect = Rectangle.Union(strokeDirtyRect, canvasRect)
            End If
        End If

        Dim screenRect As Rectangle = CanvasToScreenRect(canvasRect)
        screenRect.Intersect(picCanvas.ClientRectangle)
        If screenRect.Width > 0 AndAlso screenRect.Height > 0 Then
            picCanvas.Invalidate(screenRect)
        End If
    End Sub

    ' The rotate handle floats a fixed number of screen pixels above the top edge.
    Private Function GetRotationHandleCenter(bounds As Rectangle) As PointF
        Dim gap As Single = 30.0F / zoomFactor
        Return New PointF(bounds.Left + bounds.Width / 2.0F, bounds.Top - gap)
    End Function

    Private Function GetHitHandle(bounds As Rectangle, pt As Point) As HandleType
        Dim handleSize As Integer = CInt(Math.Max(8.0F, 12.0F / zoomFactor))
        Dim half As Integer = handleSize \ 2

        Dim rotCenter As PointF = GetRotationHandleCenter(bounds)
        Dim rectRotate As New Rectangle(CInt(rotCenter.X - half), CInt(rotCenter.Y - half), handleSize, handleSize)
        If rectRotate.Contains(pt) Then Return HandleType.Rotate

        Dim rectTL As New Rectangle(bounds.Left - half, bounds.Top - half, handleSize, handleSize)
        Dim rectTR As New Rectangle(bounds.Right - half, bounds.Top - half, handleSize, handleSize)
        Dim rectBL As New Rectangle(bounds.Left - half, bounds.Bottom - half, handleSize, handleSize)
        Dim rectBR As New Rectangle(bounds.Right - half, bounds.Bottom - half, handleSize, handleSize)

        If rectTL.Contains(pt) Then Return HandleType.TopLeft
        If rectTR.Contains(pt) Then Return HandleType.TopRight
        If rectBL.Contains(pt) Then Return HandleType.BottomLeft
        If rectBR.Contains(pt) Then Return HandleType.BottomRight

        Return HandleType.None
    End Function

    Private Sub ExtractFloatingBufferFromSelection()
        If floatingBuffer IsNot Nothing OrElse SelectionPath.PointCount = 0 Then Return

        Dim bounds As Rectangle = Rectangle.Round(SelectionPath.GetBounds())
        floatingBounds = bounds
        floatingBuffer = New Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb)

        Using g As Graphics = Graphics.FromImage(floatingBuffer)
            g.CompositingMode = CompositingMode.SourceCopy
            g.Clear(Color.Transparent)
            g.InterpolationMode = InterpolationMode.NearestNeighbor
            g.PixelOffsetMode = PixelOffsetMode.Half
            g.TranslateTransform(-bounds.X, -bounds.Y)
            g.SetClip(SelectionPath)
            g.DrawImage(canvasBitmap, 0, 0)
        End Using

        If originalFloatingBuffer IsNot Nothing Then originalFloatingBuffer.Dispose()
        originalFloatingBuffer = DirectCast(floatingBuffer.Clone(), Bitmap)

        Dim state As GraphicsState = gCanvas.Save()
        gCanvas.SetClip(SelectionPath)
        gCanvas.CompositingMode = CompositingMode.SourceCopy
        gCanvas.Clear(Color.Transparent)
        gCanvas.Restore(state)

        SaveUndoState("Create Floating Selection")
        floatingHistoryIndex = historyIndex
        ResetAngleControl()
    End Sub

    Private Sub UpdateFloatingBufferFromOriginal()
        If originalFloatingBuffer Is Nothing Then Return

        Dim w As Integer = Math.Max(1, floatingBounds.Width)
        Dim h As Integer = Math.Max(1, floatingBounds.Height)
        ' While rotated, floatingBounds is the enlarged bounding box - not the
        ' image size. Drawing the source at w x h would scale it up and clip its
        ' corners, so use the remembered unrotated size instead.
        Dim srcW As Integer = If(selectionSourceSize.IsEmpty, w, selectionSourceSize.Width)
        Dim srcH As Integer = If(selectionSourceSize.IsEmpty, h, selectionSourceSize.Height)
        If srcW < 1 Then srcW = 1
        If srcH < 1 Then srcH = 1

        Dim resizedBmp As New Bitmap(w, h, PixelFormat.Format32bppArgb)
        Using g As Graphics = Graphics.FromImage(resizedBmp)
            g.CompositingMode = CompositingMode.SourceCopy
            g.Clear(Color.Transparent)
            g.InterpolationMode = InterpolationMode.NearestNeighbor
            g.PixelOffsetMode = PixelOffsetMode.Half

            If selectionAngle <> 0.0F Then
                g.TranslateTransform(w / 2.0F, h / 2.0F)
                g.RotateTransform(selectionAngle)
                g.DrawImage(originalFloatingBuffer, -srcW / 2.0F, -srcH / 2.0F, srcW, srcH)
            Else
                g.DrawImage(originalFloatingBuffer, 0, 0, w, h)
            End If
        End Using

        If floatingBuffer IsNot Nothing Then floatingBuffer.Dispose()
        floatingBuffer = resizedBmp
    End Sub

    Private Sub ApplySelectionRotation(angle As Single)
        If ActiveText IsNot Nothing OrElse isBusy Then Return

        If floatingBuffer Is Nothing AndAlso SelectionPath.PointCount > 0 Then
            ExtractFloatingBufferFromSelection()
        End If

        ' ExtractFloatingBufferFromSelection resets the angle control; restore the
        ' requested angle so the buffer is actually rendered rotated.
        selectionAngle = angle
        If NumAngle IsNot Nothing Then
            isUpdatingAngleControl = True
            NumAngle.Value = Convert.ToDecimal(angle)
            isUpdatingAngleControl = False
        End If
        If angleSlider IsNot Nothing AndAlso angleSlider.Value <> CInt(angle) Then
            angleSlider.Value = CInt(angle)
        End If

        If originalFloatingBuffer Is Nothing Then Return

        Dim centerX As Single = floatingBounds.X + floatingBounds.Width / 2.0F
        Dim centerY As Single = floatingBounds.Y + floatingBounds.Height / 2.0F

        Dim rad As Double = angle * Math.PI / 180.0
        Dim cos As Double = Math.Abs(Math.Cos(rad))
        Dim sin As Double = Math.Abs(Math.Sin(rad))

        If selectionSourceSize.IsEmpty Then
            selectionSourceSize = New Size(originalFloatingBuffer.Width, originalFloatingBuffer.Height)
        End If
        Dim origW As Integer = selectionSourceSize.Width
        Dim origH As Integer = selectionSourceSize.Height

        Dim newW As Integer = CInt(Math.Ceiling(origW * cos + origH * sin))
        Dim newH As Integer = CInt(Math.Ceiling(origW * sin + origH * cos))

        If newW < 1 Then newW = 1
        If newH < 1 Then newH = 1

        floatingBounds = New Rectangle(CInt(Math.Round(centerX - newW / 2.0F)), CInt(Math.Round(centerY - newH / 2.0F)), newW, newH)
        UpdateFloatingBufferFromOriginal()

        SelectionPath.Reset()
        SelectionPath.AddRectangle(floatingBounds)

        ' A rotation can leave stale pixels far outside the old/new bounds (the
        ' transparent corners and the handle), so repaint the whole view.
        picCanvas.Invalidate()
    End Sub

    Private Sub UpdateStatusInfo(pt As Point)
        If StatusStrip1 Is Nothing OrElse isBusy Then Return
        EnsureStatusLabels()

        Dim statusText As String = $"X: {pt.X}, Y: {pt.Y}"

        If isDrawing Then
            Dim rect As Rectangle = GetShapeRectangle(shapeStartPoint, pt)
            statusText &= $" | Size: {rect.Width}x{rect.Height} px (Start: {shapeStartPoint.X},{shapeStartPoint.Y} -> End: {pt.X},{pt.Y})"
        ElseIf SelectionPath.PointCount > 0 OrElse floatingBuffer IsNot Nothing Then
            Dim bounds As Rectangle = If(floatingBuffer IsNot Nothing, floatingBounds, Rectangle.Round(SelectionPath.GetBounds()))
            statusText &= $" | Selection: {bounds.Width}x{bounds.Height} px (X: {bounds.X}, Y: {bounds.Y})"
        End If

        statusInfoLabel.Text = statusText
        UpdateResolutionStatus()
    End Sub

    Private Sub picCanvas_MouseDown(sender As Object, e As MouseEventArgs) Handles picCanvas.MouseDown
        If isBusy Then Return
        ResetStrokeTracking()
        picCanvas.Focus()

        Dim rawPoint As Point = ScreenToCanvas(e.Location)
        ' Only selections are clamped to the image; drawing tools may extend
        ' outside the canvas (GDI+ clips it safely).
        Dim currentCanvasPoint As Point = If(IsSelectionTool(CurrentTool), ClampCanvasPoint(rawPoint), rawPoint)
        isRightClickDraw = (e.Button = MouseButtons.Right)

        If IsSelectionTool(CurrentTool) AndAlso (SelectionPath.PointCount > 0 OrElse floatingBuffer IsNot Nothing) AndAlso
           (e.Button = MouseButtons.Left OrElse e.Button = MouseButtons.Right) Then
            Dim bounds As Rectangle = If(floatingBuffer IsNot Nothing, floatingBounds, Rectangle.Round(SelectionPath.GetBounds()))
            Dim hit As HandleType = HandleType.None
            ' Tiny selections are easier to redraw than to resize: let clicks
            ' near them start a new selection instead of grabbing a handle.
            If bounds.Width >= 16 AndAlso bounds.Height >= 16 Then
                hit = GetHitHandle(bounds, currentCanvasPoint)
            End If

            If hit <> HandleType.None AndAlso e.Button = MouseButtons.Left AndAlso ActiveText Is Nothing Then
                If hit = HandleType.Rotate Then
                    ExtractFloatingBufferFromSelection()
                    Dim cx As Single = floatingBounds.Left + floatingBounds.Width / 2.0F
                    Dim cy As Single = floatingBounds.Top + floatingBounds.Height / 2.0F
                    rotationStartPointerAngle = CSng(Math.Atan2(currentCanvasPoint.Y - cy, currentCanvasPoint.X - cx) * 180.0 / Math.PI)
                    rotationStartAngle = selectionAngle
                    isRotatingSelection = True
                    Exit Sub
                End If

                ExtractFloatingBufferFromSelection()
                isResizingSelection = True
                activeHandle = hit
                lastMovePoint = currentCanvasPoint
                Exit Sub
            End If
        End If

        If e.Button = MouseButtons.Left OrElse e.Button = MouseButtons.Right Then
            If ActiveText IsNot Nothing Then
                Dim bounds As RectangleF = GetTextCanvasBounds(ActiveText)
                If bounds.Contains(currentCanvasPoint) Then
                    If e.Button = MouseButtons.Right Then
                        Dim updatedTxt As String = InputBox("Edit text (# = new line, ## = # character):", "Edit Text", ActiveText.RawText)
                        If Not String.IsNullOrEmpty(updatedTxt) Then
                            ActiveText.RawText = updatedTxt
                            UpdateActiveTextSelection()
                        End If
                        picCanvas.Invalidate()
                        Exit Sub
                    Else
                        isMovingSelection = True
                        lastMovePoint = New Point(currentCanvasPoint.X - 1, currentCanvasPoint.Y - 1)
                        Exit Sub
                    End If
                Else
                    CommitActiveTextToCanvas()
                End If
            End If

            activeColor = GetPrimaryColor()
            Dim hasSelection As Boolean = IsSelectionTool(CurrentTool) AndAlso
                                          (SelectionPath.PointCount > 0 OrElse floatingBuffer IsNot Nothing)

            If hasSelection Then
                Dim oldSelectionBounds As Rectangle = If(floatingBuffer IsNot Nothing, floatingBounds, Rectangle.Round(SelectionPath.GetBounds()))
                oldSelectionBounds.Inflate(10, 10)

                Dim isInside As Boolean = False
                If floatingBuffer IsNot Nothing Then
                    isInside = floatingBounds.Contains(currentCanvasPoint)
                Else
                    isInside = SelectionPath.IsVisible(currentCanvasPoint) OrElse SelectionPath.GetBounds().Contains(currentCanvasPoint)
                End If

                If isInside Then
                    ExtractFloatingBufferFromSelection()
                    isMovingSelection = True
                    lastMovePoint = currentCanvasPoint

                    If e.Button = MouseButtons.Right AndAlso floatingBuffer IsNot Nothing AndAlso ActiveText Is Nothing Then
                        gCanvas.CompositingMode = If(IsReplaceMode, CompositingMode.SourceCopy, CompositingMode.SourceOver)
                        gCanvas.DrawImage(floatingBuffer, floatingBounds)
                        isModified = True
                        SaveUndoState("Stamp Selection")
                        picCanvas.Invalidate()
                    End If
                    Exit Sub
                Else
                    CommitFloatingBuffer()
                    SelectionPath.Reset()
                    picCanvas.Invalidate()
                    UpdateClipboardButtons()
                    ' Fall through so this click immediately starts the new
                    ' selection/shape instead of only clearing the old one.
                End If
            End If

            If CurrentTool = ToolType.Curve Then
                If curveState = 0 Then
                    isDrawing = True
                    curveState = 1
                    curveStart = currentCanvasPoint
                    curveEnd = currentCanvasPoint
                    curveControl1 = currentCanvasPoint
                    curveControl2 = currentCanvasPoint
                ElseIf curveState = 2 Then
                    ' Remove the temporary straight line immediately so the canvas
                    ' shows only the curve being shaped, and so the finished curve
                    ' becomes a single undo step.
                    BeginCurveEditing()
                    curveControl1 = currentCanvasPoint
                    curveControl2 = currentCanvasPoint
                    isDrawing = True
                End If
                picCanvas.Invalidate()
                Exit Sub
            End If

            If CurrentTool = ToolType.Triangle Then
                If triangleState = 0 Then
                    isDrawing = True
                    triangleState = 1
                    triA = currentCanvasPoint
                    triB = currentCanvasPoint
                    triC = currentCanvasPoint
                ElseIf triangleState = 2 Then
                    BeginTriangleEditing()
                    triC = currentCanvasPoint
                    isDrawing = True
                End If
                picCanvas.Invalidate()
                Exit Sub
            End If

            Select Case CurrentTool
                Case ToolType.ColorPicker
                    If currentCanvasPoint.X >= 0 AndAlso currentCanvasPoint.X < canvasBitmap.Width AndAlso currentCanvasPoint.Y >= 0 AndAlso currentCanvasPoint.Y < canvasBitmap.Height Then
                        Dim pickedColor As Color = canvasBitmap.GetPixel(currentCanvasPoint.X, currentCanvasPoint.Y)
                        If e.Button = MouseButtons.Left Then
                            PrimaryColor = pickedColor
                        Else
                            SecondaryColor = pickedColor
                        End If
                        SyncActiveTextColors()
                    End If
                    Exit Sub

                Case ToolType.SprayPaint
                    isDrawing = True
                    lastCanvasPoint = currentCanvasPoint
                    DrawSpray(currentCanvasPoint)
                    Exit Sub

                Case ToolType.GradientBrush, ToolType.GradientRay
                    isDrawing = True
                    BeginGradientStroke(currentCanvasPoint)
                    If CurrentTool = ToolType.GradientBrush Then DrawGradientBrushAtPoint(currentCanvasPoint)
                    lastCanvasPoint = currentCanvasPoint
                    Exit Sub

                Case ToolType.Eraser
                    isDrawing = True
                    lastCanvasPoint = currentCanvasPoint
                    EraseAtPoint(currentCanvasPoint, currentCanvasPoint)
                    Exit Sub

                Case ToolType.Fill
                    ExecuteFloodFill(currentCanvasPoint, activeColor, WandTolerance)
                    picCanvas.Invalidate()
                    Exit Sub

                Case ToolType.ReplaceColor
                    Dim targetColor As Color = canvasBitmap.GetPixel(Math.Max(0, Math.Min(canvasBitmap.Width - 1, currentCanvasPoint.X)),
                                                                 Math.Max(0, Math.Min(canvasBitmap.Height - 1, currentCanvasPoint.Y)))
                    ExecuteReplaceColor(targetColor, activeColor, WandTolerance)
                    picCanvas.Invalidate()
                    Exit Sub

                Case ToolType.Text
                    Dim txt As String = InputBox("Enter text (# = new line, ## = # character):", "Text Tool", "")
                    If Not String.IsNullOrEmpty(txt) Then
                        ActiveText = New ActiveTextObject() With {
                            .RawText = txt,
                            .Position = currentCanvasPoint,
                            .TextFont = DirectCast(ActiveTextFont.Clone(), Font),
                            .TextColor = GetPrimaryColor(),
                            .BackColor = GetSecondaryColor(),
                            .IsRightClick = isRightClickDraw
                        }
                        UpdateActiveTextSelection()
                    End If
                    picCanvas.Invalidate()
                    Exit Sub

                Case ToolType.SelectMagicWand
                    ExecuteMagicWandSelection(currentCanvasPoint)
                    picCanvas.Invalidate()
                    Exit Sub

                Case ToolType.SelectLasso
                    SelectionPath.Reset()
                    If brushMaskBmp IsNot Nothing Then brushMaskBmp.Dispose()
                    If gBrushMask IsNot Nothing Then gBrushMask.Dispose()

                    brushMaskBmp = New Bitmap(canvasBitmap.Width, canvasBitmap.Height, PixelFormat.Format32bppArgb)
                    gBrushMask = Graphics.FromImage(brushMaskBmp)
                    gBrushMask.CompositingMode = CompositingMode.SourceCopy
                    gBrushMask.Clear(Color.Transparent)
                    gBrushMask.SmoothingMode = SmoothingMode.None

                    lassoPoints.Clear()
                    lassoPoints.Add(currentCanvasPoint)
                    lastCanvasPoint = currentCanvasPoint
                    shapeStartPoint = currentCanvasPoint
                    isDrawing = True
                    Exit Sub

                Case ToolType.SelectBrush
                    SelectionPath.Reset()
                    If brushMaskBmp IsNot Nothing Then brushMaskBmp.Dispose()
                    If gBrushMask IsNot Nothing Then gBrushMask.Dispose()

                    brushMaskBmp = New Bitmap(canvasBitmap.Width, canvasBitmap.Height, PixelFormat.Format32bppArgb)
                    gBrushMask = Graphics.FromImage(brushMaskBmp)
                    gBrushMask.CompositingMode = CompositingMode.SourceCopy
                    gBrushMask.Clear(Color.Transparent)
                    gBrushMask.SmoothingMode = SmoothingMode.None

                    Using b As New SolidBrush(Color.FromArgb(128, 0, 120, 215))
                        Dim half As Single = BrushSize / 2.0F
                        gBrushMask.FillEllipse(b, currentCanvasPoint.X - half, currentCanvasPoint.Y - half, BrushSize, BrushSize)
                    End Using

                    lastCanvasPoint = currentCanvasPoint
                    isDrawing = True
                    InvalidateCanvasRect(New Rectangle(CInt(currentCanvasPoint.X - BrushSize), CInt(currentCanvasPoint.Y - BrushSize), BrushSize * 2, BrushSize * 2))
                    Exit Sub
            End Select

            isDrawing = True
            lastCanvasPoint = currentCanvasPoint
            shapeStartPoint = currentCanvasPoint
            shapeEndPoint = currentCanvasPoint

            If CurrentTool = ToolType.Pencil Then
                DrawBrushShape(currentCanvasPoint)
            ElseIf CurrentTool = ToolType.SelectRect Then
                SelectionPath.Reset()
            End If

        ElseIf e.Button = MouseButtons.Middle Then
            isPanning = True
            startPanPoint = e.Location
        End If
    End Sub

    Private Function GradientChannel(fromValue As Byte, toValue As Byte, t As Single) As Integer
        Dim value As Double = CDbl(fromValue) + (CDbl(toValue) - CDbl(fromValue)) * CDbl(t)
        If Double.IsNaN(value) OrElse Double.IsInfinity(value) Then value = 0.0
        Return Math.Max(0, Math.Min(255, CInt(Math.Round(value))))
    End Function

    ' One radial "sphere" dab: primary in the middle, secondary at the edge.
    ' A later dab only replaces a pixel where it is closer to its own centre,
    ' so the trail keeps both colours instead of turning into one flat colour.
    Private Sub DrawGradientStamp(target As Graphics, pt As Point)
        If BrushSize <= 0 OrElse gradientStrokeBmp Is Nothing OrElse gradientWeights Is Nothing Then Return

        Dim width As Integer = gradientStrokeBmp.Width
        Dim height As Integer = gradientStrokeBmp.Height
        Dim radius As Single = BrushSize / 2.0F
        Dim centerColor As Color = GetPrimaryColor()
        Dim edgeColor As Color = GetSecondaryColor()

        Dim data As BitmapData = gradientStrokeBmp.LockBits(
            New Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb)

        Try
            Dim x0 As Integer = Math.Max(0, CInt(Math.Floor(pt.X - radius)))
            Dim x1 As Integer = Math.Min(width - 1, CInt(Math.Ceiling(pt.X + radius)))
            Dim y0 As Integer = Math.Max(0, CInt(Math.Floor(pt.Y - radius)))
            Dim y1 As Integer = Math.Min(height - 1, CInt(Math.Ceiling(pt.Y + radius)))

            For y As Integer = y0 To y1
                Dim dy As Single = y - pt.Y
                For x As Integer = x0 To x1
                    Dim dx As Single = x - pt.X
                    Dim distance As Single = CSng(Math.Sqrt(dx * dx + dy * dy))
                    If distance > radius Then Continue For

                    Dim t As Single = distance / radius
                    Dim weight As Single = 1.0F - t
                    Dim index As Integer = y * width + x
                    If weight <= gradientWeights(index) Then Continue For

                    gradientWeights(index) = weight

                    Dim a As Integer = GradientChannel(centerColor.A, edgeColor.A, t)
                    Dim r As Integer = GradientChannel(centerColor.R, edgeColor.R, t)
                    Dim g As Integer = GradientChannel(centerColor.G, edgeColor.G, t)
                    Dim b As Integer = GradientChannel(centerColor.B, edgeColor.B, t)

                    ' Write bytes directly: packing into Integer overflows when
                    ' the alpha channel sets the sign bit.
                    Dim pixel As Byte() = {CByte(b), CByte(g), CByte(r), CByte(a)}
                    Marshal.Copy(pixel, 0, IntPtr.Add(data.Scan0, y * data.Stride + x * 4), 4)
                Next
            Next
        Finally
            gradientStrokeBmp.UnlockBits(data)
        End Try
    End Sub

    Private Sub ClearGradientBuffer()
        If gradientStrokeBmp Is Nothing Then Return
        Using g As Graphics = Graphics.FromImage(gradientStrokeBmp)
            g.Clear(Color.Transparent)
        End Using
        If gradientWeights IsNot Nothing Then
            For i As Integer = 0 To gradientWeights.Length - 1
                gradientWeights(i) = 0.0F
            Next
        End If
    End Sub

    Private Sub DrawGradientBrushAtPoint(pt As Point)
        If gradientStrokeBmp Is Nothing Then Return

        ClearGradientBuffer()
        Using g As Graphics = Graphics.FromImage(gradientStrokeBmp)
            DrawGradientStamp(g, pt)
        End Using

        Dim margin As Integer = BrushSize + 2
        InvalidateCanvasRect(New Rectangle(CInt(pt.X - margin), CInt(pt.Y - margin), margin * 2, margin * 2))
    End Sub

    Private Sub DrawGradientBrushLine(pt1 As Point, pt2 As Point)
        If gradientStrokeBmp Is Nothing Then Return

        ' Lay down overlapping radial dabs, one per pixel of travel. The weight
        ' buffer keeps the strongest (most central) dab at every pixel.
        Dim dx As Single = pt2.X - pt1.X
        Dim dy As Single = pt2.Y - pt1.Y
        Dim distance As Single = CSng(Math.Sqrt(dx * dx + dy * dy))
        Dim steps As Integer = Math.Max(1, CInt(Math.Ceiling(distance)))

        Using g As Graphics = Graphics.FromImage(gradientStrokeBmp)
            For i As Integer = 1 To steps
                Dim t As Single = i / CSng(steps)
                Dim x As Integer = CInt(Math.Round(pt1.X + dx * t))
                Dim y As Integer = CInt(Math.Round(pt1.Y + dy * t))
                DrawGradientStamp(g, New Point(x, y))
            Next
        End Using

        isModified = True
        Dim margin As Integer = BrushSize + 2
        InvalidateCanvasRect(New Rectangle(CInt(Math.Min(pt1.X, pt2.X) - margin),
                                           CInt(Math.Min(pt1.Y, pt2.Y) - margin),
                                           CInt(Math.Abs(dx) + margin * 2),
                                           CInt(Math.Abs(dy) + margin * 2)))
    End Sub

    Private Sub BeginGradientStroke(pt As Point)
        If canvasBitmap Is Nothing Then Return

        If gradientStrokeBmp IsNot Nothing Then gradientStrokeBmp.Dispose()
        gradientStrokeBmp = New Bitmap(canvasBitmap.Width, canvasBitmap.Height, PixelFormat.Format32bppArgb)
        ReDim gradientWeights(canvasBitmap.Width * canvasBitmap.Height - 1)
        Using g As Graphics = Graphics.FromImage(gradientStrokeBmp)
            g.Clear(Color.Transparent)
        End Using
        gradientStrokeLast = pt
        gradientStrokeStart = pt
        CaptureStrokeBefore()
    End Sub

    Private Sub CommitGradientStroke()
        If gradientStrokeBmp Is Nothing Then Return

        Dim oldMode As CompositingMode = gCanvas.CompositingMode
        gCanvas.CompositingMode = If(IsReplaceMode, CompositingMode.SourceCopy, CompositingMode.SourceOver)
        gCanvas.DrawImage(gradientStrokeBmp, 0, 0)
        gCanvas.CompositingMode = oldMode

        gradientStrokeBmp.Dispose()
        gradientStrokeBmp = Nothing
        isModified = True
        picCanvas.Invalidate()
    End Sub

    Private Sub DrawSpray(pt As Point)
        If isDrawing AndAlso Not strokeCaptureActive Then CaptureStrokeBefore()
        gCanvas.CompositingMode = If(IsReplaceMode, CompositingMode.SourceCopy, CompositingMode.SourceOver)
        Dim rnd As New Random()
        Dim density As Integer = BrushSize * 2
        Using b As New SolidBrush(activeColor)
            For i As Integer = 0 To density - 1
                Dim radius As Double = rnd.NextDouble() * (BrushSize / 2.0)
                Dim angle As Double = rnd.NextDouble() * 2 * Math.PI
                Dim x As Integer = CInt(pt.X + radius * Math.Cos(angle))
                Dim y As Integer = CInt(pt.Y + radius * Math.Sin(angle))
                If x >= 0 AndAlso x < canvasBitmap.Width AndAlso y >= 0 AndAlso y < canvasBitmap.Height Then
                    gCanvas.FillRectangle(b, x, y, 1, 1)
                End If
            Next
        End Using
        isModified = True

        Dim margin As Integer = BrushSize + 2
        InvalidateCanvasRect(New Rectangle(pt.X - margin, pt.Y - margin, margin * 2, margin * 2))
    End Sub

    Private Sub EraseAtPoint(pt1 As Point, pt2 As Point)
        If isDrawing AndAlso Not strokeCaptureActive Then CaptureStrokeBefore()
        Dim oldMode As CompositingMode = gCanvas.CompositingMode
        gCanvas.CompositingMode = CompositingMode.SourceCopy
        Using p As New Pen(Color.Transparent, BrushSize)
            p.StartCap = LineCap.Round
            p.EndCap = LineCap.Round
            gCanvas.SmoothingMode = SmoothingMode.None
            gCanvas.DrawLine(p, pt1, pt2)
        End Using
        gCanvas.CompositingMode = oldMode
        isModified = True

        Dim margin As Integer = BrushSize + 2
        Dim minX As Integer = Math.Min(pt1.X, pt2.X) - margin
        Dim minY As Integer = Math.Min(pt1.Y, pt2.Y) - margin
        Dim maxX As Integer = Math.Max(pt1.X, pt2.X) + margin
        Dim maxY As Integer = Math.Max(pt1.Y, pt2.Y) + margin
        InvalidateCanvasRect(New Rectangle(minX, minY, maxX - minX, maxY - minY))
    End Sub

    Private Function GetTextCanvasBounds(txtObj As ActiveTextObject) As RectangleF
        If txtObj Is Nothing OrElse txtObj.TextFont Is Nothing Then Return RectangleF.Empty
        Dim fmt As New StringFormat()
        fmt.Alignment = ActiveTextAlignment
        Dim sz As SizeF = gCanvas.MeasureString(txtObj.GetFormattedText(), txtObj.TextFont, New PointF(0, 0), fmt)
        Return New RectangleF(txtObj.Position.X, txtObj.Position.Y, sz.Width, sz.Height)
    End Function

    Public Sub UpdateActiveTextSelection()
        If ActiveText Is Nothing Then Return

        ActiveText.TextFont = DirectCast(ActiveTextFont.Clone(), Font)

        Dim rect As RectangleF = GetTextCanvasBounds(ActiveText)
        SelectionPath.Reset()
        SelectionPath.AddRectangle(rect)
        floatingBounds = Rectangle.Round(rect)
    End Sub

    Public Sub CommitActiveTextToCanvas()
        If ActiveText Is Nothing Then Return

        Dim oldMode As CompositingMode = gCanvas.CompositingMode
        gCanvas.CompositingMode = If(IsReplaceMode, CompositingMode.SourceCopy, CompositingMode.SourceOver)
        gCanvas.TextRenderingHint = Drawing.Text.TextRenderingHint.AntiAliasGridFit

        Dim fmt As New StringFormat()
        fmt.Alignment = ActiveTextAlignment
        Dim textBounds As RectangleF = GetTextCanvasBounds(ActiveText)

        If Not TextTransparentBackground Then
            Using bgBrush As New SolidBrush(ActiveText.BackColor)
                gCanvas.FillRectangle(bgBrush, textBounds)
            End Using
        End If

        Using b As New SolidBrush(ActiveText.TextColor)
            gCanvas.DrawString(ActiveText.GetFormattedText(), ActiveText.TextFont, b, ActiveText.Position, fmt)
        End Using

        gCanvas.CompositingMode = oldMode
        ActiveText = Nothing
        SelectionPath.Reset()

        SaveUndoState("Insert Text")
        picCanvas.Invalidate()
    End Sub

    Private Sub picCanvas_MouseMove(sender As Object, e As MouseEventArgs) Handles picCanvas.MouseMove
        If isBusy Then Return
        Dim rawPoint As Point = ScreenToCanvas(e.Location)
        Dim currentCanvasPoint As Point = If(IsSelectionTool(CurrentTool), ClampCanvasPoint(rawPoint), rawPoint)
        UpdateStatusInfo(currentCanvasPoint)

        If isRotatingSelection Then
            Dim cx As Single = floatingBounds.Left + floatingBounds.Width / 2.0F
            Dim cy As Single = floatingBounds.Top + floatingBounds.Height / 2.0F
            Dim pointerAngle As Single = CSng(Math.Atan2(currentCanvasPoint.Y - cy, currentCanvasPoint.X - cx) * 180.0 / Math.PI)
            Dim newAngle As Single = rotationStartAngle + pointerAngle - rotationStartPointerAngle
            While newAngle < 0.0F
                newAngle += 360.0F
            End While
            While newAngle >= 360.0F
                newAngle -= 360.0F
            End While
            If (Control.ModifierKeys And Keys.Shift) = Keys.Shift Then
                newAngle = CSng(Math.Round(newAngle / 15.0) * 15.0)
                If newAngle >= 360.0F Then newAngle = 0.0F
            End If

            If Math.Abs(newAngle - selectionAngle) > 0.05F Then
                isUpdatingAngleControl = True
                NumAngle.Value = Convert.ToDecimal(newAngle)
                isUpdatingAngleControl = False
                selectionAngle = newAngle
                ApplySelectionRotation(newAngle)
            End If
            Exit Sub
        End If

        If isResizingSelection Then
            Dim dx As Integer = currentCanvasPoint.X - lastMovePoint.X
            Dim dy As Integer = currentCanvasPoint.Y - lastMovePoint.Y

            Dim oldRect As Rectangle = floatingBounds
            Dim newRect As Rectangle = floatingBounds

            Select Case activeHandle
                Case HandleType.TopLeft
                    Dim newW As Integer = floatingBounds.Width - dx
                    Dim newH As Integer = floatingBounds.Height - dy
                    If KeepSquareResize Then
                        Dim side As Integer = Math.Max(newW, newH)
                        newW = side
                        newH = side
                    End If
                    newRect.X = floatingBounds.Right - newW
                    newRect.Y = floatingBounds.Bottom - newH
                    newRect.Width = newW
                    newRect.Height = newH

                Case HandleType.TopRight
                    Dim newW As Integer = floatingBounds.Width + dx
                    Dim newH As Integer = floatingBounds.Height - dy
                    If KeepSquareResize Then
                        Dim side As Integer = Math.Max(newW, newH)
                        newW = side
                        newH = side
                    End If
                    newRect.Y = floatingBounds.Bottom - newH
                    newRect.Width = newW
                    newRect.Height = newH

                Case HandleType.BottomLeft
                    Dim newW As Integer = floatingBounds.Width - dx
                    Dim newH As Integer = floatingBounds.Height + dy
                    If KeepSquareResize Then
                        Dim side As Integer = Math.Max(newW, newH)
                        newW = side
                        newH = side
                    End If
                    newRect.X = floatingBounds.Right - newW
                    newRect.Width = newW
                    newRect.Height = newH

                Case HandleType.BottomRight
                    Dim newW As Integer = floatingBounds.Width + dx
                    Dim newH As Integer = floatingBounds.Height + dy
                    If KeepSquareResize Then
                        Dim side As Integer = Math.Max(newW, newH)
                        newW = side
                        newH = side
                    End If
                    newRect.Width = newW
                    newRect.Height = newH
            End Select

            If newRect.Width > 2 AndAlso newRect.Height > 2 Then
                floatingBounds = newRect
                If selectionAngle = 0.0F Then
                    selectionSourceSize = New Size(newRect.Width, newRect.Height)
                ElseIf originalFloatingBuffer IsNot Nothing Then
                    ' While rotated the grippers change the bounding box; scale the
                    ' unrotated source by the same ratio so the content shrinks/grows
                    ' instead of staying fixed and getting clipped.
                    If selectionSourceSize.IsEmpty Then selectionSourceSize = originalFloatingBuffer.Size
                    Dim sx As Single = CSng(newRect.Width) / Math.Max(1, oldRect.Width)
                    Dim sy As Single = CSng(newRect.Height) / Math.Max(1, oldRect.Height)
                    Dim sw As Integer = Math.Max(1, CInt(Math.Round(selectionSourceSize.Width * sx)))
                    Dim sh As Integer = Math.Max(1, CInt(Math.Round(selectionSourceSize.Height * sy)))
                    selectionSourceSize = New Size(sw, sh)
                End If
                UpdateFloatingBufferFromOriginal()
                SelectionPath.Reset()
                SelectionPath.AddRectangle(floatingBounds)
                lastMovePoint = currentCanvasPoint

                ' Full repaint: the rotation handle sits outside the bounds, so a
                ' small union rect would leave it behind as a ghost.
                picCanvas.Invalidate()
            End If
            Exit Sub
        End If

        If isMovingSelection Then
            Dim dx As Integer = currentCanvasPoint.X - lastMovePoint.X
            Dim dy As Integer = currentCanvasPoint.Y - lastMovePoint.Y

            If dx <> 0 OrElse dy <> 0 Then
                If ActiveText IsNot Nothing Then
                    ActiveText.Position = New Point(ActiveText.Position.X + dx, ActiveText.Position.Y + dy)
                    UpdateActiveTextSelection()
                ElseIf SelectionPath.PointCount > 0 Then
                    Dim mat As New Matrix()
                    mat.Translate(dx, dy)
                    SelectionPath.Transform(mat)
                    If floatingBuffer IsNot Nothing Then
                        floatingBounds.Offset(dx, dy)
                        If (Control.ModifierKeys And Keys.Control) = Keys.Control Then
                            gCanvas.CompositingMode = If(IsReplaceMode, CompositingMode.SourceCopy, CompositingMode.SourceOver)
                            gCanvas.DrawImage(floatingBuffer, floatingBounds)
                        End If
                    End If
                End If

                ' Full repaint so the rotation handle follows the selection.
                picCanvas.Invalidate()

                lastMovePoint = currentCanvasPoint
            End If
            Exit Sub
        End If

        If isDrawing Then
            Select Case CurrentTool
                Case ToolType.Pencil
                    If currentCanvasPoint <> lastCanvasPoint Then
                        DrawLineOnCanvas(lastCanvasPoint, currentCanvasPoint)
                        lastCanvasPoint = currentCanvasPoint
                    End If

                Case ToolType.Eraser
                    If currentCanvasPoint <> lastCanvasPoint Then
                        EraseAtPoint(lastCanvasPoint, currentCanvasPoint)
                        lastCanvasPoint = currentCanvasPoint
                    End If

                Case ToolType.SprayPaint
                    If currentCanvasPoint <> lastCanvasPoint Then
                        lastCanvasPoint = currentCanvasPoint
                        DrawSpray(currentCanvasPoint)
                    End If

                Case ToolType.GradientBrush, ToolType.GradientRay
                    If currentCanvasPoint <> gradientStrokeLast Then
                        If CurrentTool = ToolType.GradientRay Then
                            ' Rays are redrawn from the press point every move.
                            DrawGradientBrushLine(gradientStrokeStart, currentCanvasPoint)
                        Else
                            DrawGradientBrushLine(gradientStrokeLast, currentCanvasPoint)
                        End If
                        gradientStrokeLast = currentCanvasPoint
                        lastCanvasPoint = currentCanvasPoint
                    End If

                Case ToolType.Curve
                    Dim pts As New List(Of Point) From {curveStart, curveEnd, curveControl1, curveControl2, currentCanvasPoint}
                    Dim minX As Integer = pts.Min(Function(p) p.X)
                    Dim minY As Integer = pts.Min(Function(p) p.Y)
                    Dim maxX As Integer = pts.Max(Function(p) p.X)
                    Dim maxY As Integer = pts.Max(Function(p) p.Y)

                    If curveState = 1 Then
                        curveEnd = currentCanvasPoint
                        curveControl1 = currentCanvasPoint
                        curveControl2 = currentCanvasPoint
                    ElseIf curveState = 2 Then
                        curveControl1 = currentCanvasPoint
                        curveControl2 = currentCanvasPoint
                    End If

                    Dim margin As Integer = BrushSize + 10
                    InvalidateCanvasRect(New Rectangle(minX - margin, minY - margin, (maxX - minX) + margin * 2, (maxY - minY) + margin * 2))

                Case ToolType.Triangle
                    Dim oldPt As Point = If(triangleState = 1, triB, triC)
                    If triangleState = 1 Then
                        triB = currentCanvasPoint
                    ElseIf triangleState = 2 Then
                        triC = currentCanvasPoint
                    End If

                    Dim pts As New List(Of Point) From {triA, triB, triC, oldPt}
                    Dim m As Integer = BrushSize + 6
                    Dim minX As Integer = pts.Min(Function(p) p.X) - m
                    Dim minY As Integer = pts.Min(Function(p) p.Y) - m
                    Dim maxX As Integer = pts.Max(Function(p) p.X) + m
                    Dim maxY As Integer = pts.Max(Function(p) p.Y) + m
                    InvalidateCanvasRect(New Rectangle(minX, minY, maxX - minX, maxY - minY))

                Case ToolType.SelectRect
                    Dim oldBounds As Rectangle = GetShapeRectangle(shapeStartPoint, shapeEndPoint)
                    shapeEndPoint = currentCanvasPoint
                    Dim newBounds As Rectangle = GetShapeRectangle(shapeStartPoint, currentCanvasPoint)

                    SelectionPath.Reset()
                    SelectionPath.AddRectangle(newBounds)

                    Dim unionRect As Rectangle = Rectangle.Union(oldBounds, newBounds)
                    unionRect.Inflate(10, 10)
                    InvalidateCanvasRect(unionRect)

                Case ToolType.SelectLasso
                    If lastCanvasPoint <> currentCanvasPoint AndAlso gBrushMask IsNot Nothing Then
                        lassoPoints.Add(currentCanvasPoint)
                        Using p As New Pen(Color.FromArgb(128, 0, 120, 215), 1.0F)
                            gBrushMask.DrawLine(p, lastCanvasPoint, currentCanvasPoint)
                        End Using

                        Dim minX As Integer = Math.Min(lastCanvasPoint.X, currentCanvasPoint.X) - 5
                        Dim minY As Integer = Math.Min(lastCanvasPoint.Y, currentCanvasPoint.Y) - 5
                        Dim maxX As Integer = Math.Max(lastCanvasPoint.X, currentCanvasPoint.X) + 5
                        Dim maxY As Integer = Math.Max(lastCanvasPoint.Y, currentCanvasPoint.Y) + 5

                        lastCanvasPoint = currentCanvasPoint
                        InvalidateCanvasRect(New Rectangle(minX, minY, maxX - minX, maxY - minY))
                    End If

                Case ToolType.SelectBrush
                    If lastCanvasPoint <> currentCanvasPoint AndAlso gBrushMask IsNot Nothing Then
                        Using p As New Pen(Color.FromArgb(128, 0, 120, 215), BrushSize)
                            p.StartCap = LineCap.Round
                            p.EndCap = LineCap.Round
                            gBrushMask.DrawLine(p, lastCanvasPoint, currentCanvasPoint)
                        End Using

                        Dim margin As Integer = BrushSize + 5
                        Dim minX As Integer = Math.Min(lastCanvasPoint.X, currentCanvasPoint.X) - margin
                        Dim minY As Integer = Math.Min(lastCanvasPoint.Y, currentCanvasPoint.Y) - margin
                        Dim maxX As Integer = Math.Max(lastCanvasPoint.X, currentCanvasPoint.X) + margin
                        Dim maxY As Integer = Math.Max(lastCanvasPoint.Y, currentCanvasPoint.Y) + margin

                        lastCanvasPoint = currentCanvasPoint
                        InvalidateCanvasRect(New Rectangle(minX, minY, maxX - minX, maxY - minY))
                    End If

                Case Else
                    Dim oldRect As Rectangle = GetShapeRectangle(shapeStartPoint, shapeEndPoint)
                    shapeEndPoint = currentCanvasPoint
                    Dim newRect As Rectangle = GetShapeRectangle(shapeStartPoint, shapeEndPoint)

                    Dim unionRect As Rectangle = Rectangle.Union(oldRect, newRect)
                    unionRect.Inflate(CInt(BrushSize) + 5, CInt(BrushSize) + 5)
                    InvalidateCanvasRect(unionRect)
            End Select
        ElseIf isPanning Then
            panOffset.X += (e.X - startPanPoint.X)
            panOffset.Y += (e.Y - startPanPoint.Y)
            startPanPoint = e.Location

            ClampPanOffset()
            UpdateScrollbars()
            picCanvas.Invalidate()
        End If
    End Sub

    Private Sub picCanvas_MouseUp(sender As Object, e As MouseEventArgs) Handles picCanvas.MouseUp
        If isBusy Then Return
        If e.Button = MouseButtons.Left OrElse e.Button = MouseButtons.Right Then
            If isRotatingSelection Then
                isRotatingSelection = False
                Exit Sub
            End If

            If isResizingSelection Then
                isResizingSelection = False
                activeHandle = HandleType.None
                UpdateFloatingBufferFromOriginal()
                Exit Sub
            End If

            If isMovingSelection Then
                isMovingSelection = False
                Exit Sub
            End If

            If CurrentTool = ToolType.Curve Then
                If curveState = 1 Then
                    ' First stage is a real line with its own undo step, so
                    ' stopping here leaves a normal line rather than a preview.
                    CommitCurveAsLine()
                    curveState = 2
                    isDrawing = False
                    picCanvas.Invalidate()
                ElseIf curveState = 2 Then
                    CommitCurveToCanvas()
                    curveState = 0
                    isDrawing = False
                    picCanvas.Invalidate()
                End If
                Exit Sub
            End If

            If CurrentTool = ToolType.Triangle Then
                If triangleState = 1 Then
                    CommitTriangleAsLine()
                    triangleState = 2
                    isDrawing = False
                    picCanvas.Invalidate()
                ElseIf triangleState = 2 Then
                    CommitTriangleToCanvas()
                    triangleState = 0
                    isDrawing = False
                    picCanvas.Invalidate()
                End If
                Exit Sub
            End If

            If isDrawing Then
                Select Case CurrentTool
                    Case ToolType.Pencil
                        SaveUndoState("Pencil / Brush")
                    Case ToolType.Eraser
                        SaveUndoState("Eraser")
                    Case ToolType.SprayPaint
                        SaveUndoState("Spray Paint")
                    Case ToolType.GradientBrush, ToolType.GradientRay
                        CommitGradientStroke()
                        SaveUndoState("Gradient Brush")
                    Case ToolType.SelectLasso
                        If brushMaskBmp IsNot Nothing Then
                            BeginBusy("Please Wait... Processing Selection")
                            Try
                                If lassoPoints.Count > 2 Then
                                    Using b As New SolidBrush(Color.FromArgb(128, 0, 120, 215))
                                        gBrushMask.FillPolygon(b, lassoPoints.ToArray())
                                    End Using
                                End If

                                Dim w As Integer = brushMaskBmp.Width
                                Dim h As Integer = brushMaskBmp.Height
                                Dim visited(w - 1, h - 1) As Boolean

                                Dim rect As New Rectangle(0, 0, w, h)
                                Dim bmpData As BitmapData = brushMaskBmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb)
                                Dim pixels(w * h - 1) As Integer
                                Marshal.Copy(bmpData.Scan0, pixels, 0, pixels.Length)
                                brushMaskBmp.UnlockBits(bmpData)

                                For y As Integer = 0 To h - 1
                                    Dim rowOffset As Integer = y * w
                                    For x As Integer = 0 To w - 1
                                        If (pixels(rowOffset + x) And &HFF000000) <> 0 Then
                                            visited(x, y) = True
                                        End If
                                    Next
                                Next

                                SelectionPath = BitmaskToPath(visited, w, h)
                                If SelectionPath.PointCount > 0 Then
                                    floatingBounds = Rectangle.Round(SelectionPath.GetBounds())
                                End If

                                gBrushMask.Dispose()
                                gBrushMask = Nothing
                                brushMaskBmp.Dispose()
                                brushMaskBmp = Nothing
                                lassoPoints.Clear()
                            Finally
                                EndBusy()
                            End Try
                        End If

                    Case ToolType.SelectBrush
                        If brushMaskBmp IsNot Nothing Then
                            BeginBusy("Please Wait... Processing Selection")
                            Try
                                Dim w As Integer = brushMaskBmp.Width
                                Dim h As Integer = brushMaskBmp.Height
                                Dim visited(w - 1, h - 1) As Boolean

                                Dim rect As New Rectangle(0, 0, w, h)
                                Dim bmpData As BitmapData = brushMaskBmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb)
                                Dim pixels(w * h - 1) As Integer
                                Marshal.Copy(bmpData.Scan0, pixels, 0, pixels.Length)
                                brushMaskBmp.UnlockBits(bmpData)

                                For y As Integer = 0 To h - 1
                                    Dim rowOffset As Integer = y * w
                                    For x As Integer = 0 To w - 1
                                        If (pixels(rowOffset + x) And &HFF000000) <> 0 Then
                                            visited(x, y) = True
                                        End If
                                    Next
                                Next

                                SelectionPath = BitmaskToPath(visited, w, h)
                                If SelectionPath.PointCount > 0 Then
                                    floatingBounds = Rectangle.Round(SelectionPath.GetBounds())
                                End If

                                gBrushMask.Dispose()
                                gBrushMask = Nothing
                                brushMaskBmp.Dispose()
                                brushMaskBmp = Nothing
                            Finally
                                EndBusy()
                            End Try
                        End If

                    Case ToolType.SelectRect
                        If SelectionPath.PointCount > 0 Then
                            floatingBounds = Rectangle.Round(SelectionPath.GetBounds())
                        End If

                    Case ToolType.Fill, ToolType.ReplaceColor, ToolType.Text, ToolType.SelectMagicWand, ToolType.ColorPicker
                    Case Else
                        CommitShapeToCanvas()
                End Select
            End If

            isDrawing = False
            ResetStrokeTracking()
            UpdateClipboardButtons()
            picCanvas.Invalidate()
        ElseIf e.Button = MouseButtons.Middle Then
            isPanning = False
        End If
    End Sub

    Private Sub picCanvas_MouseWheel(sender As Object, e As MouseEventArgs) Handles picCanvas.MouseWheel
        If isBusy Then Return
        If e.Delta = 0 Then Return
        Dim newZoom As Single = If(e.Delta > 0, zoomFactor * 1.25F, zoomFactor / 1.25F)
        ZoomAtScreenPoint(newZoom, e.Location)
    End Sub

    Private Sub ZoomAtScreenPoint(requestedZoom As Single, screenPoint As Point)
        If isBusy OrElse canvasBitmap Is Nothing OrElse zoomFactor <= 0.0F Then Return

        Dim newZoom As Single = Math.Max(0.1F, Math.Min(64.0F, requestedZoom))
        If Math.Abs(newZoom - zoomFactor) < 0.0001F Then Return

        Dim renderPan As PointF = GetRenderPanOffset()
        Dim anchorCanvasX As Single = (screenPoint.X - renderPan.X) / zoomFactor
        Dim anchorCanvasY As Single = (screenPoint.Y - renderPan.Y) / zoomFactor
        zoomFactor = newZoom
        panOffset.X = screenPoint.X - anchorCanvasX * zoomFactor
        panOffset.Y = screenPoint.Y - anchorCanvasY * zoomFactor

        RecreateGridBrush()
        ClampPanOffset()
        UpdateScrollbars()
        UpdateZoomButtonStates()
        picCanvas.Invalidate()
    End Sub

    Private Sub UpdateZoomButtonStates()
        If ToolStripButton1 Is Nothing OrElse ToolStripButton2 Is Nothing OrElse ToolStripButton3 Is Nothing Then Return
        ToolStripButton1.Enabled = zoomFactor < 64.0F
        ToolStripButton2.Enabled = Math.Abs(zoomFactor - 1.0F) > 0.0001F
        ToolStripButton3.Enabled = zoomFactor > 0.1F
    End Sub

    Private Function CanvasViewCenter() As Point
        Return New Point(picCanvas.ClientSize.Width \ 2, picCanvas.ClientSize.Height \ 2)
    End Function

    Private Sub ToolStripButton1_Click(sender As Object, e As EventArgs) Handles ToolStripButton1.Click
        ZoomAtScreenPoint(zoomFactor * 1.25F, CanvasViewCenter())
    End Sub

    Private Sub ToolStripButton2_Click(sender As Object, e As EventArgs) Handles ToolStripButton2.Click
        ZoomAtScreenPoint(1.0F, CanvasViewCenter())
    End Sub

    Private Sub ToolStripButton3_Click(sender As Object, e As EventArgs) Handles ToolStripButton3.Click
        ZoomAtScreenPoint(zoomFactor / 1.25F, CanvasViewCenter())
    End Sub

    Private Sub ClampPanOffset()
        If canvasBitmap Is Nothing Then Exit Sub

        Dim scaledWidth As Single = canvasBitmap.Width * zoomFactor
        Dim scaledHeight As Single = canvasBitmap.Height * zoomFactor

        If scaledWidth <= picCanvas.Width Then
            panOffset.X = If(CenterCanvasInViewport, (picCanvas.Width - scaledWidth) / 2.0F, 0)
        Else
            Dim minX As Single = picCanvas.Width - scaledWidth
            Dim maxX As Single = 0
            panOffset.X = Math.Max(minX, Math.Min(maxX, panOffset.X))
        End If

        If scaledHeight <= picCanvas.Height Then
            panOffset.Y = If(CenterCanvasInViewport, (picCanvas.Height - scaledHeight) / 2.0F, 0)
        Else
            Dim minY As Single = picCanvas.Height - scaledHeight
            Dim maxY As Single = 0
            panOffset.Y = Math.Max(minY, Math.Min(maxY, panOffset.Y))
        End If
    End Sub

    ' One brush stamp. Both the single click and the stroke use this exact same
    ' primitive, so their rasterization (and any half-pixel GDI+ offset) matches.
    Private Sub DrawBrushDab(g As Graphics, b As Brush, pt As Point)
        If BrushSize = 1 Then
            g.FillRectangle(b, pt.X, pt.Y, 1, 1)
        Else
            Dim half As Single = BrushSize / 2.0F
            g.FillEllipse(b, pt.X - half, pt.Y - half, BrushSize, BrushSize)
        End If
    End Sub

    Private Sub DrawBrushShape(pt As Point)
        If isDrawing AndAlso Not strokeCaptureActive Then CaptureStrokeBefore()
        gCanvas.CompositingMode = If(IsReplaceMode, CompositingMode.SourceCopy, CompositingMode.SourceOver)
        gCanvas.SmoothingMode = SmoothingMode.None

        Using b As New SolidBrush(activeColor)
            DrawBrushDab(gCanvas, b, pt)
        End Using

        Dim margin As Integer = BrushSize + 2
        InvalidateCanvasRect(New Rectangle(pt.X - margin, pt.Y - margin, margin * 2, margin * 2))
    End Sub

    Private Sub DrawLineOnCanvas(pt1 As Point, pt2 As Point)
        If isDrawing AndAlso Not strokeCaptureActive Then CaptureStrokeBefore()
        gCanvas.CompositingMode = If(IsReplaceMode, CompositingMode.SourceCopy, CompositingMode.SourceOver)
        gCanvas.SmoothingMode = SmoothingMode.None

        Dim dx As Integer = pt2.X - pt1.X
        Dim dy As Integer = pt2.Y - pt1.Y
        Dim steps As Integer = Math.Max(Math.Abs(dx), Math.Abs(dy))

        Using b As New SolidBrush(activeColor)
            For i As Integer = 1 To steps
                Dim x As Integer = pt1.X + CInt(Math.Floor(dx * i / CSng(steps) + 0.5))
                Dim y As Integer = pt1.Y + CInt(Math.Floor(dy * i / CSng(steps) + 0.5))
                DrawBrushDab(gCanvas, b, New Point(x, y))
            Next
        End Using

        Dim margin As Integer = BrushSize + 2
        Dim minX As Integer = Math.Min(pt1.X, pt2.X) - margin
        Dim minY As Integer = Math.Min(pt1.Y, pt2.Y) - margin
        Dim maxX As Integer = Math.Max(pt1.X, pt2.X) + margin
        Dim maxY As Integer = Math.Max(pt1.Y, pt2.Y) + margin

        InvalidateCanvasRect(New Rectangle(minX, minY, maxX - minX, maxY - minY))
    End Sub

    ' GDI+ centres a 1px Pen on the path, which shifts a rectangle up/left by a
    ' pixel and leaves its top-left corner open. Draw 1px rectangles on exact
    ' pixel rows/columns instead; both preview and commit use this same routine.
    Private Sub DrawShapeRectangleOutline(target As Graphics, rect As Rectangle, clr As Color, thickness As Integer)
        If thickness <= 1 Then
            Using b As New SolidBrush(clr)
                target.FillRectangle(b, rect.Left, rect.Top, rect.Width, 1)
                target.FillRectangle(b, rect.Left, rect.Bottom - 1, rect.Width, 1)
                target.FillRectangle(b, rect.Left, rect.Top, 1, rect.Height)
                target.FillRectangle(b, rect.Right - 1, rect.Top, 1, rect.Height)
            End Using
        Else
            Using p As New Pen(clr, thickness)
                p.Alignment = PenAlignment.Inset
                p.StartCap = LineCap.Round
                p.EndCap = LineCap.Round
                target.DrawRectangle(p, rect)
            End Using
        End If
    End Sub

    Private Function GetShapeRectangle(p1 As Point, p2 As Point) As Rectangle
        Dim x As Integer = Math.Min(p1.X, p2.X)
        Dim y As Integer = Math.Min(p1.Y, p2.Y)
        Dim w As Integer = Math.Abs(p1.X - p2.X) + 1
        Dim h As Integer = Math.Abs(p1.Y - p2.Y) + 1
        Return New Rectangle(x, y, w, h)
    End Function

    Private Function GetEffectiveRectangleRoundness(rect As Rectangle) As Integer
        Return Math.Max(0, Math.Min(Roundness, Math.Min(rect.Width, rect.Height) \ 2))
    End Function

    Private Function GetRectanglePathWithRoundedCorners(rect As Rectangle, radius As Integer) As GraphicsPath
        Dim path As New GraphicsPath()
        Dim clampedRadius As Integer = Math.Max(0, Math.Min(radius, Math.Min(rect.Width, rect.Height) \ 2))
        If rect.Width < 4 OrElse rect.Height < 4 OrElse clampedRadius = 0 Then
            path.AddRectangle(rect)
            Return path
        End If

        Dim d As Integer = clampedRadius * 2
        If d <= 2 Then
            path.AddRectangle(rect)
            Return path
        End If

        Dim r As New Rectangle(rect.X, rect.Y, d, d)
        path.AddArc(r, 180, 90)
        r.X = rect.Right - d
        path.AddArc(r, 270, 90)
        r.Y = rect.Bottom - d
        path.AddArc(r, 0, 90)
        r.X = rect.Left
        path.AddArc(r, 90, 90)
        path.CloseFigure()
        Return path
    End Function

    Private Function GetRoundedRectangleOutlinePath(rect As Rectangle, radius As Integer, thickness As Integer) As GraphicsPath
        Dim borderPath As New GraphicsPath(FillMode.Alternate)
        Using outerPath As GraphicsPath = GetRectanglePathWithRoundedCorners(rect, radius)
            borderPath.AddPath(outerPath, False)
        End Using

        thickness = Math.Max(1, thickness)
        Dim innerRect As New Rectangle(rect.X + thickness, rect.Y + thickness,
                                       rect.Width - thickness * 2, rect.Height - thickness * 2)
        If innerRect.Width > 0 AndAlso innerRect.Height > 0 Then
            Dim innerRadius As Integer = Math.Max(0, radius - thickness)
            Using innerPath As GraphicsPath = GetRectanglePathWithRoundedCorners(innerRect, innerRadius)
                borderPath.AddPath(innerPath, False)
            End Using
        End If

        Return borderPath
    End Function

    Private Sub DrawRoundedRectangleOutline(target As Graphics, rect As Rectangle, clr As Color, thickness As Integer, radius As Integer)
        Using borderPath As GraphicsPath = GetRoundedRectangleOutlinePath(rect, radius, thickness)
            Using brush As New SolidBrush(clr)
                target.FillPath(brush, borderPath)
            End Using
        End Using
    End Sub

    Private Function GetPolygonPoints(rect As Rectangle, sides As Integer) As PointF()
        Dim pts(sides - 1) As PointF
        Dim rx As Single = rect.Width / 2.0F
        Dim ry As Single = rect.Height / 2.0F
        Dim cx As Single = rect.Left + rx
        Dim cy As Single = rect.Top + ry

        For i As Integer = 0 To sides - 1
            Dim angle As Double = i * 2 * Math.PI / sides - Math.PI / 2
            pts(i) = New PointF(CSng(cx + rx * Math.Cos(angle)), CSng(cy + ry * Math.Sin(angle)))
        Next
        Return pts
    End Function

    Private Function GetStarPoints(rect As Rectangle, pointsCount As Integer) As PointF()
        Dim totalPoints As Integer = pointsCount * 2
        Dim pts(totalPoints - 1) As PointF
        Dim rx As Single = rect.Width / 2.0F
        Dim ry As Single = rect.Height / 2.0F
        Dim cx As Single = rect.Left + rx
        Dim cy As Single = rect.Top + ry
        Dim innerRatio As Single = 0.4F

        For i As Integer = 0 To totalPoints - 1
            Dim angle As Double = i * Math.PI / pointsCount - Math.PI / 2
            Dim curRx As Single = If(i Mod 2 = 0, rx, rx * innerRatio)
            Dim curRy As Single = If(i Mod 2 = 0, ry, ry * innerRatio)

            pts(i) = New PointF(CSng(cx + curRx * Math.Cos(angle)), CSng(cy + curRy * Math.Sin(angle)))
        Next
        Return pts
    End Function

    ' Both the preview and the committed stroke go through these two routines,
    ' so the only difference is the resolution they are rasterised at.
    Private Sub DrawCurveInto(target As Graphics, asBezier As Boolean)
        target.CompositingMode = If(IsReplaceMode, CompositingMode.SourceCopy, CompositingMode.SourceOver)
        target.SmoothingMode = SmoothingMode.None

        Using p As New Pen(GetPrimaryColor(), BrushSize)
            p.StartCap = LineCap.Round
            p.EndCap = LineCap.Round
            If asBezier Then
                target.DrawBezier(p, curveStart, curveControl1, curveControl2, curveEnd)
            Else
                target.DrawLine(p, curveStart, curveEnd)
            End If
        End Using
    End Sub

    Private Sub DrawBrushLineInto(target As Graphics, p1 As Point, p2 As Point)
        target.CompositingMode = If(IsReplaceMode, CompositingMode.SourceCopy, CompositingMode.SourceOver)
        target.SmoothingMode = SmoothingMode.None
        Using p As New Pen(GetPrimaryColor(), BrushSize)
            p.StartCap = LineCap.Round
            p.EndCap = LineCap.Round
            target.DrawLine(p, p1, p2)
        End Using
    End Sub

    Private Sub DrawOutlinePolygon(target As Graphics, pts As PointF(), clr As Color, thickness As Integer)
        If thickness <= 1 Then
            Using b As New SolidBrush(clr)
                For i As Integer = 0 To pts.Length - 1
                    Dim p1 As PointF = pts(i)
                    Dim p2 As PointF = pts((i + 1) Mod pts.Length)
                    Dim steps As Integer = Math.Max(Math.Abs(CInt(p2.X - p1.X)), Math.Abs(CInt(p2.Y - p1.Y)))
                    If steps <= 0 Then Continue For
                    For s As Integer = 1 To steps
                        Dim x As Integer = CInt(Math.Floor(p1.X + (p2.X - p1.X) * s / steps + 0.5))
                        Dim y As Integer = CInt(Math.Floor(p1.Y + (p2.Y - p1.Y) * s / steps + 0.5))
                        target.FillRectangle(b, x, y, 1, 1)
                    Next
                Next
            End Using
        Else
            Using p As New Pen(clr, thickness)
                p.StartCap = LineCap.Round
                p.EndCap = LineCap.Round
                target.DrawPolygon(p, pts)
            End Using
        End If
    End Sub

    Private Sub DrawTriangleInto(target As Graphics)
        Dim pts As PointF() = {
            New PointF(triA.X, triA.Y),
            New PointF(triB.X, triB.Y),
            New PointF(triC.X, triC.Y)
        }
        target.CompositingMode = If(IsReplaceMode, CompositingMode.SourceCopy, CompositingMode.SourceOver)
        target.SmoothingMode = SmoothingMode.None

        Dim drawPrimary As Color = GetPrimaryColor()
        Dim drawSecondary As Color = GetSecondaryColor()

        If CurrentShapeFill = ShapeFillMode.SolidPrimary OrElse CurrentShapeFill = ShapeFillMode.FillSecondary Then
            Dim fillColor As Color = If(CurrentShapeFill = ShapeFillMode.SolidPrimary, drawPrimary, drawSecondary)
            Using b As New SolidBrush(fillColor)
                target.FillPolygon(b, pts)
            End Using
        End If

        If CurrentShapeFill <> ShapeFillMode.SolidPrimary Then
            DrawOutlinePolygon(target, pts, drawPrimary, BrushSize)
        End If
    End Sub

    Private Sub SetTriangleDirtyRect(includeC As Boolean)
        Dim pts As New List(Of Point) From {triA, triB}
        If includeC Then pts.Add(triC)
        Dim m As Integer = BrushSize + 4
        Dim minX As Integer = pts.Min(Function(p) p.X) - m
        Dim minY As Integer = pts.Min(Function(p) p.Y) - m
        Dim maxX As Integer = pts.Max(Function(p) p.X) + m
        Dim maxY As Integer = pts.Max(Function(p) p.Y) + m
        strokeDirtyRect = New Rectangle(minX, minY, maxX - minX, maxY - minY)
    End Sub

    Private Sub CommitTriangleAsLine()
        If isDrawing AndAlso Not strokeCaptureActive Then CaptureStrokeBefore()
        DrawBrushLineInto(gCanvas, triA, triB)
        SetTriangleDirtyRect(False)
        SaveUndoState("Triangle (Line)")
        triangleLineHistoryIndex = historyIndex
    End Sub

    Private Sub BeginTriangleEditing()
        If triangleLineHistoryIndex > 0 AndAlso triangleLineHistoryIndex = historyIndex AndAlso
           triangleLineHistoryIndex < historyList.Count Then
            Dim item As HistoryItem = historyList(triangleLineHistoryIndex)
            If item.State Is Nothing Then
                ApplyChangesToCanvas(item.Changes, True)
                historyIndex -= 1
            Else
                historyIndex = triangleLineHistoryIndex
                RestoreHistoryState(triangleLineHistoryIndex - 1)
            End If
            historyBytes -= item.ByteCost
            item.Dispose()
            historyList.RemoveAt(triangleLineHistoryIndex)
        End If
        triangleLineHistoryIndex = -1
        If Not strokeCaptureActive Then CaptureStrokeBefore()
        picCanvas.Invalidate()
    End Sub

    Private Sub CommitTriangleToCanvas()
        If isDrawing AndAlso Not strokeCaptureActive Then CaptureStrokeBefore()
        DrawTriangleInto(gCanvas)
        SetTriangleDirtyRect(True)
        SaveUndoState("Shape: Triangle")
    End Sub

    Private Sub SetCurveDirtyRect(includeControls As Boolean)
        Dim pts As New List(Of Point) From {curveStart, curveEnd}
        If includeControls Then
            pts.Add(curveControl1)
            pts.Add(curveControl2)
        End If
        Dim m As Integer = BrushSize + 4
        Dim minX As Integer = pts.Min(Function(p) p.X) - m
        Dim minY As Integer = pts.Min(Function(p) p.Y) - m
        Dim maxX As Integer = pts.Max(Function(p) p.X) + m
        Dim maxY As Integer = pts.Max(Function(p) p.Y) + m
        strokeDirtyRect = New Rectangle(minX, minY, maxX - minX, maxY - minY)
    End Sub

    Private Sub CommitCurveAsLine()
        If isDrawing AndAlso Not strokeCaptureActive Then CaptureStrokeBefore()
        DrawCurveInto(gCanvas, False)
        SetCurveDirtyRect(False)
        SaveUndoState("Curve (Line)")
        curveLineHistoryIndex = historyIndex
    End Sub

    Private Sub BeginCurveEditing()
        If curveLineHistoryIndex > 0 AndAlso curveLineHistoryIndex = historyIndex AndAlso
           curveLineHistoryIndex < historyList.Count Then
            Dim item As HistoryItem = historyList(curveLineHistoryIndex)
            If item.State Is Nothing Then
                ApplyChangesToCanvas(item.Changes, True)
                historyIndex -= 1
            Else
                historyIndex = curveLineHistoryIndex
                RestoreHistoryState(curveLineHistoryIndex - 1)
            End If
            historyBytes -= item.ByteCost
            item.Dispose()
            historyList.RemoveAt(curveLineHistoryIndex)
        End If
        curveLineHistoryIndex = -1

        ' Capture the clean, pre-line canvas now so the Bezier committed on
        ' mouse-up is one delta step from this state.
        If Not strokeCaptureActive Then CaptureStrokeBefore()
        picCanvas.Invalidate()
    End Sub

    Private Sub CommitCurveToCanvas()
        If isDrawing AndAlso Not strokeCaptureActive Then CaptureStrokeBefore()

        DrawCurveInto(gCanvas, True)
        SetCurveDirtyRect(True)
        SaveUndoState("Curve")
    End Sub

    Private Sub DrawShapeInto(target As Graphics, rect As Rectangle)
        target.CompositingMode = If(IsReplaceMode, CompositingMode.SourceCopy, CompositingMode.SourceOver)
        target.SmoothingMode = SmoothingMode.None

        Dim drawPrimary As Color = GetPrimaryColor()
        Dim drawSecondary As Color = GetSecondaryColor()

        If CurrentShapeFill = ShapeFillMode.SolidPrimary OrElse CurrentShapeFill = ShapeFillMode.FillSecondary Then
            Dim fillColor As Color = If(CurrentShapeFill = ShapeFillMode.SolidPrimary, drawPrimary, drawSecondary)
            Using b As New SolidBrush(fillColor)
                Select Case CurrentTool
                    Case ToolType.Rectangle
                        Dim fillCornerRadius As Integer = GetEffectiveRectangleRoundness(rect)
                        If fillCornerRadius = 0 Then
                            target.FillRectangle(b, rect)
                        Else
                            Dim state As GraphicsState = target.Save()
                            Try
                                target.SetClip(rect, CombineMode.Intersect)
                                target.PixelOffsetMode = PixelOffsetMode.Half
                                Using path As GraphicsPath = GetRectanglePathWithRoundedCorners(rect, fillCornerRadius)
                                    target.FillPath(b, path)
                                End Using
                            Finally
                                target.Restore(state)
                            End Try
                        End If
                    Case ToolType.Ellipse
                        target.FillEllipse(b, rect)
                    Case ToolType.Triangle
                        Dim pts() As PointF = {
                            New PointF(rect.Left + rect.Width / 2.0F, rect.Top),
                            New PointF(rect.Right - 1, rect.Bottom - 1),
                            New PointF(rect.Left, rect.Bottom - 1)
                        }
                        target.FillPolygon(b, pts)
                    Case ToolType.Hexagon
                        target.FillPolygon(b, GetPolygonPoints(rect, 6))
                    Case ToolType.Star
                        target.FillPolygon(b, GetStarPoints(rect, 5))
                End Select
            End Using
        End If

        If CurrentShapeFill <> ShapeFillMode.SolidPrimary Then
            Using p As New Pen(drawPrimary, BrushSize)
                p.Alignment = PenAlignment.Inset
                p.StartCap = LineCap.Round
                p.EndCap = LineCap.Round

                Select Case CurrentTool
                    Case ToolType.Rectangle
                        Dim outlineCornerRadius As Integer = GetEffectiveRectangleRoundness(rect)
                        If outlineCornerRadius = 0 Then
                            DrawShapeRectangleOutline(target, rect, drawPrimary, BrushSize)
                        Else
                            DrawRoundedRectangleOutline(target, rect, drawPrimary, BrushSize, outlineCornerRadius)
                        End If
                    Case ToolType.Ellipse
                        target.DrawEllipse(p, rect)
                    Case ToolType.Line
                        target.DrawLine(p, shapeStartPoint, shapeEndPoint)
                    Case ToolType.Triangle
                        Dim pts() As PointF = {
                            New PointF(rect.Left + rect.Width / 2.0F, rect.Top),
                            New PointF(rect.Right - 1, rect.Bottom - 1),
                            New PointF(rect.Left, rect.Bottom - 1)
                        }
                        target.DrawPolygon(p, pts)
                    Case ToolType.Hexagon
                        target.DrawPolygon(p, GetPolygonPoints(rect, 6))
                    Case ToolType.Star
                        target.DrawPolygon(p, GetStarPoints(rect, 5))
                End Select
            End Using
        End If
    End Sub

    Private Sub CommitShapeToCanvas()
        If isDrawing AndAlso Not strokeCaptureActive Then CaptureStrokeBefore()
        Dim rect As Rectangle = GetShapeRectangle(shapeStartPoint, shapeEndPoint)

        If CurrentTool = ToolType.Line Then
            If Math.Abs(shapeStartPoint.X - shapeEndPoint.X) < 2 AndAlso Math.Abs(shapeStartPoint.Y - shapeEndPoint.Y) < 2 Then
                Return
            End If
        Else
            If rect.Width < 2 OrElse rect.Height < 2 Then
                Return
            End If
        End If

        DrawShapeInto(gCanvas, rect)
        SaveUndoState($"Shape: {CurrentTool}")
    End Sub

    Private Function BlendColors(bgArgb As Integer, fgColor As Color) As Integer
        If fgColor.A = 255 Then Return fgColor.ToArgb()
        If fgColor.A = 0 Then Return bgArgb

        Dim bgA As Byte = CByte((bgArgb >> 24) And &HFF)
        Dim bgR As Byte = CByte((bgArgb >> 16) And &HFF)
        Dim bgG As Byte = CByte((bgArgb >> 8) And &HFF)
        Dim bgB As Byte = CByte(bgArgb And &HFF)

        Dim fgA As Single = fgColor.A / 255.0F
        Dim invFgA As Single = 1.0F - fgA

        Dim outA As Single = fgA + (bgA / 255.0F) * invFgA
        If outA <= 0.0F Then Return 0

        Dim outR As Byte = CByte(Math.Min(255, (fgColor.R * fgA + bgR * (bgA / 255.0F) * invFgA) / outA))
        Dim outG As Byte = CByte(Math.Min(255, (fgColor.G * fgA + bgG * (bgA / 255.0F) * invFgA) / outA))
        Dim outB As Byte = CByte(Math.Min(255, (fgColor.B * fgA + bgB * (bgA / 255.0F) * invFgA) / outA))
        Dim finalA As Byte = CByte(Math.Min(255, outA * 255.0F))

        Return (CInt(finalA) << 24) Or (CInt(outR) << 16) Or (CInt(outG) << 8) Or CInt(outB)
    End Function

    Private Function MatchesArgb(pixel As Integer, exact As Boolean, targetArgb As Integer,
                                 tr As Integer, tg As Integer, tb As Integer, ta As Integer,
                                 threshold As Integer) As Boolean
        If exact Then Return pixel = targetArgb
        Dim a As Integer = (pixel >> 24) And &HFF
        Dim r As Integer = (pixel >> 16) And &HFF
        Dim g As Integer = (pixel >> 8) And &HFF
        Dim b As Integer = pixel And &HFF
        Return Math.Abs(r - tr) <= threshold AndAlso Math.Abs(g - tg) <= threshold AndAlso
               Math.Abs(b - tb) <= threshold AndAlso Math.Abs(a - ta) <= threshold
    End Function

    Private Function FillSpanMatch(pixels As Integer(), idx As Integer, exact As Boolean,
                                   targetArgb As Integer, tr As Integer, tg As Integer, tb As Integer,
                                   ta As Integer, threshold As Integer, visited As System.Collections.BitArray) As Boolean
        If visited IsNot Nothing AndAlso visited(idx) Then Return False
        Return MatchesArgb(pixels(idx), exact, targetArgb, tr, tg, tb, ta, threshold)
    End Function

    ' Scanline flood fill: one pass per contiguous row span instead of four
    ' neighbour checks and a queue push for every single pixel.
    Private Sub FloodFillPixels(pixels As Integer(), w As Integer, h As Integer, startPt As Point,
                                targetArgb As Integer, fillArgb As Integer, threshold As Integer,
                                fillColor As Color)
        Dim exact As Boolean = (threshold = 0)
        Dim visited As New System.Collections.BitArray(w * h)
        Dim tr As Integer = (targetArgb >> 16) And &HFF
        Dim tg As Integer = (targetArgb >> 8) And &HFF
        Dim tb As Integer = targetArgb And &HFF
        Dim ta As Integer = (targetArgb >> 24) And &HFF

        Dim stackX As New Stack(Of Integer)()
        Dim stackY As New Stack(Of Integer)()
        stackX.Push(startPt.X)
        stackY.Push(startPt.Y)

        While stackX.Count > 0
            Dim sy As Integer = stackY.Pop()
            Dim sx As Integer = stackX.Pop()
            If sx < 0 OrElse sx >= w OrElse sy < 0 OrElse sy >= h Then Continue While

            Dim rowBase As Integer = sy * w
            Dim x As Integer = sx
            While x > 0 AndAlso FillSpanMatch(pixels, rowBase + x - 1, exact, targetArgb, tr, tg, tb, ta, threshold, visited)
                x -= 1
            End While

            Dim spanAbove As Boolean = False
            Dim spanBelow As Boolean = False
            While x < w
                Dim idx As Integer = rowBase + x
                If Not FillSpanMatch(pixels, idx, exact, targetArgb, tr, tg, tb, ta, threshold, visited) Then Exit While

                pixels(idx) = If(IsReplaceMode, fillArgb, BlendColors(pixels(idx), fillColor))
                If visited IsNot Nothing Then visited(idx) = True

                If sy > 0 Then
                    Dim upIdx As Integer = idx - w
                    Dim upMatch As Boolean = FillSpanMatch(pixels, upIdx, exact, targetArgb, tr, tg, tb, ta, threshold, visited)
                    If Not spanAbove AndAlso upMatch Then
                        stackX.Push(x)
                        stackY.Push(sy - 1)
                        spanAbove = True
                    ElseIf spanAbove AndAlso Not upMatch Then
                        spanAbove = False
                    End If
                End If

                If sy < h - 1 Then
                    Dim downIdx As Integer = idx + w
                    Dim downMatch As Boolean = FillSpanMatch(pixels, downIdx, exact, targetArgb, tr, tg, tb, ta, threshold, visited)
                    If Not spanBelow AndAlso downMatch Then
                        stackX.Push(x)
                        stackY.Push(sy + 1)
                        spanBelow = True
                    ElseIf spanBelow AndAlso Not downMatch Then
                        spanBelow = False
                    End If
                End If

                x += 1
            End While
        End While
    End Sub

    Private Async Sub ExecuteFloodFill(startPt As Point, fillColor As Color, tolerance As Integer)
        If startPt.X < 0 OrElse startPt.X >= canvasBitmap.Width OrElse startPt.Y < 0 OrElse startPt.Y >= canvasBitmap.Height OrElse isBusy Then Return

        BeginBusy("Please Wait... Filling Area")

        Try
            Await Task.Run(Sub()
                               SyncLock canvasLock
                                   Dim w As Integer = canvasBitmap.Width
                                   Dim h As Integer = canvasBitmap.Height

                                   Dim rect As New Rectangle(0, 0, w, h)
                                   Dim bmpData As BitmapData = canvasBitmap.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb)
                                   Dim pixels(w * h - 1) As Integer
                                   Marshal.Copy(bmpData.Scan0, pixels, 0, pixels.Length)

                                   Dim targetArgb As Integer = pixels(startPt.Y * w + startPt.X)
                                   Dim fillArgb As Integer = fillColor.ToArgb()

                                   If targetArgb = fillArgb AndAlso IsReplaceMode Then
                                       canvasBitmap.UnlockBits(bmpData)
                                       Return
                                   End If

                                   Dim threshold As Integer = CInt((tolerance / 64.0) * 255)
                                   FloodFillPixels(pixels, w, h, startPt, targetArgb, fillArgb, threshold, fillColor)

                                   Marshal.Copy(pixels, 0, bmpData.Scan0, pixels.Length)
                                   canvasBitmap.UnlockBits(bmpData)
                               End SyncLock
                           End Sub)
            SaveUndoState("Flood Fill")
        Finally
            EndBusy()
            picCanvas.Invalidate()
        End Try
    End Sub

    Private Async Sub ExecuteReplaceColor(oldColor As Color, newColor As Color, tolerance As Integer)
        If isBusy Then Return
        BeginBusy("Please Wait... Replacing Color")
        Try
            Await Task.Run(Sub()
                               SyncLock canvasLock
                                   Dim w As Integer = canvasBitmap.Width
                                   Dim h As Integer = canvasBitmap.Height

                                   Dim rect As New Rectangle(0, 0, w, h)
                                   Dim bmpData As BitmapData = canvasBitmap.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb)
                                   Dim pixels(w * h - 1) As Integer
                                   Marshal.Copy(bmpData.Scan0, pixels, 0, pixels.Length)

                                   Dim threshold As Integer = CInt((tolerance / 64.0) * 255)
                                   Dim newArgb As Integer = newColor.ToArgb()
                                   Dim oldArgb As Integer = oldColor.ToArgb()
                                   Dim exact As Boolean = (threshold = 0)
                                   Dim tr As Integer = (oldArgb >> 16) And &HFF
                                   Dim tg As Integer = (oldArgb >> 8) And &HFF
                                   Dim tb As Integer = oldArgb And &HFF
                                   Dim ta As Integer = (oldArgb >> 24) And &HFF

                                   For i As Integer = 0 To pixels.Length - 1
                                       If MatchesArgb(pixels(i), exact, oldArgb, tr, tg, tb, ta, threshold) Then
                                           pixels(i) = If(IsReplaceMode, newArgb, BlendColors(pixels(i), newColor))
                                       End If
                                   Next

                                   Marshal.Copy(pixels, 0, bmpData.Scan0, pixels.Length)
                                   canvasBitmap.UnlockBits(bmpData)
                               End SyncLock
                           End Sub)
            SaveUndoState("Replace Color")
        Finally
            EndBusy()
            picCanvas.Invalidate()
        End Try
    End Sub

    Private Async Sub ExecuteMagicWandSelection(startPt As Point)
        If startPt.X < 0 OrElse startPt.X >= canvasBitmap.Width OrElse startPt.Y < 0 OrElse startPt.Y >= canvasBitmap.Height OrElse isBusy Then Return

        BeginBusy("Please Wait... Selecting Area")
        Try
            Await Task.Run(Sub()
                               SyncLock canvasLock
                                   CommitFloatingBuffer()
                                   SelectionPath.Reset()

                                   Dim w As Integer = canvasBitmap.Width
                                   Dim h As Integer = canvasBitmap.Height

                                   Dim rect As New Rectangle(0, 0, w, h)
                                   Dim bmpData As BitmapData = canvasBitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb)
                                   Dim pixels(w * h - 1) As Integer
                                   Marshal.Copy(bmpData.Scan0, pixels, 0, pixels.Length)
                                   canvasBitmap.UnlockBits(bmpData)

                                   Dim targetArgb As Integer = pixels(startPt.Y * w + startPt.X)
                                   Dim targetColor As Color = Color.FromArgb(targetArgb)
                                   Dim threshold As Integer = CInt((WandTolerance / 64.0) * 255)

                                   Dim visited(w - 1, h - 1) As Boolean

                                   If WandColorOnly Then
                                       For y As Integer = 0 To h - 1
                                           Dim rowOffset As Integer = y * w
                                           For x As Integer = 0 To w - 1
                                               If IsColorMatchFast(pixels(rowOffset + x), targetColor, threshold) Then
                                                   visited(x, y) = True
                                               End If
                                           Next
                                       Next
                                   Else
                                       Dim q As New Queue(Of Integer)(10000)
                                       Dim startIdx As Integer = startPt.Y * w + startPt.X
                                       q.Enqueue(startIdx)
                                       visited(startPt.X, startPt.Y) = True

                                       While q.Count > 0
                                           Dim idx As Integer = q.Dequeue()
                                           Dim cx As Integer = idx Mod w
                                           Dim cy As Integer = idx \ w

                                           If cx < w - 1 AndAlso Not visited(cx + 1, cy) AndAlso IsColorMatchFast(pixels(idx + 1), targetColor, threshold) Then
                                               visited(cx + 1, cy) = True
                                               q.Enqueue(idx + 1)
                                           End If
                                           If cx > 0 AndAlso Not visited(cx - 1, cy) AndAlso IsColorMatchFast(pixels((cx - 1) + cy * w), targetColor, threshold) Then
                                               visited(cx - 1, cy) = True
                                               q.Enqueue(idx - 1)
                                           End If
                                           If cy < h - 1 AndAlso Not visited(cx, cy + 1) AndAlso IsColorMatchFast(pixels(idx + w), targetColor, threshold) Then
                                               visited(cx, cy + 1) = True
                                               q.Enqueue(idx + w)
                                           End If
                                           If cy > 0 AndAlso Not visited(cx, cy - 1) AndAlso IsColorMatchFast(pixels(idx - w), targetColor, threshold) Then
                                               visited(cx, cy - 1) = True
                                               q.Enqueue(idx - w)
                                           End If
                                       End While
                                   End If

                                   SelectionPath = BitmaskToPath(visited, w, h)
                                   If SelectionPath.PointCount > 0 Then
                                       floatingBounds = Rectangle.Round(SelectionPath.GetBounds())
                                   End If
                               End SyncLock
                           End Sub)
        Finally
            EndBusy()
        End Try
    End Sub

    Private Function BitmaskToPath(visited(,) As Boolean, w As Integer, h As Integer) As GraphicsPath
        Dim path As New GraphicsPath()
        Dim edges As New Dictionary(Of Point, List(Of Point))()

        Dim minX As Integer = w, minY As Integer = h
        Dim maxX As Integer = -1, maxY As Integer = -1

        For y As Integer = 0 To h - 1
            For x As Integer = 0 To w - 1
                If visited(x, y) Then
                    If x < minX Then minX = x
                    If x > maxX Then maxX = x
                    If y < minY Then minY = y
                    If y > maxY Then maxY = y
                End If
            Next
        Next

        If maxX < minX OrElse maxY < minY Then Return path

        For y As Integer = minY To maxY
            For x As Integer = minX To maxX
                If visited(x, y) Then
                    If y = 0 OrElse Not visited(x, y - 1) Then
                        AddEdgeToDict(edges, New Point(x, y), New Point(x + 1, y))
                    End If
                    If x = w - 1 OrElse Not visited(x + 1, y) Then
                        AddEdgeToDict(edges, New Point(x + 1, y), New Point(x + 1, y + 1))
                    End If
                    If y = h - 1 OrElse Not visited(x, y + 1) Then
                        AddEdgeToDict(edges, New Point(x + 1, y + 1), New Point(x, y + 1))
                    End If
                    If x = 0 OrElse Not visited(x - 1, y) Then
                        AddEdgeToDict(edges, New Point(x, y + 1), New Point(x, y))
                    End If
                End If
            Next
        Next

        If edges.Count = 0 Then Return path

        While edges.Count > 0
            Dim startPt As Point = edges.Keys.First()
            Dim currentPt As Point = startPt
            Dim polyPoints As New List(Of Point)()
            Dim stepCount As Integer = 0

            While True
                polyPoints.Add(currentPt)
                stepCount += 1

                If Not edges.ContainsKey(currentPt) OrElse edges(currentPt).Count = 0 OrElse stepCount > 100000 Then
                    Exit While
                End If

                Dim nextPt As Point = edges(currentPt)(0)
                edges(currentPt).RemoveAt(0)
                If edges(currentPt).Count = 0 Then edges.Remove(currentPt)

                currentPt = nextPt
                If currentPt = startPt Then Exit While
            End While

            If polyPoints.Count >= 3 Then
                Dim simplified As List(Of Point) = SimplifyCollinearPoints(polyPoints)
                If simplified.Count >= 3 Then
                    path.AddPolygon(simplified.ToArray())
                End If
            End If
        End While

        Return path
    End Function

    Private Sub AddEdgeToDict(dict As Dictionary(Of Point, List(Of Point)), p1 As Point, p2 As Point)
        Dim lst As List(Of Point) = Nothing
        If Not dict.TryGetValue(p1, lst) Then
            lst = New List(Of Point)()
            dict(p1) = lst
        End If
        lst.Add(p2)
    End Sub

    Private Function SimplifyCollinearPoints(pts As List(Of Point)) As List(Of Point)
        If pts.Count < 3 Then Return pts
        Dim result As New List(Of Point)()
        Dim count As Integer = pts.Count

        For i As Integer = 0 To count - 1
            Dim prevPt As Point = pts((i - 1 + count) Mod count)
            Dim currPt As Point = pts(i)
            Dim nextPt As Point = pts((i + 1) Mod count)

            Dim dx1 As Long = CLng(currPt.X) - CLng(prevPt.X)
            Dim dy1 As Long = CLng(currPt.Y) - CLng(prevPt.Y)
            Dim dx2 As Long = CLng(nextPt.X) - CLng(currPt.X)
            Dim dy2 As Long = CLng(nextPt.Y) - CLng(currPt.Y)

            If dx1 * dy2 <> dx2 * dy1 Then
                result.Add(currPt)
            End If
        Next
        Return result
    End Function

    Private Function IsColorMatchFast(pixelArgb As Integer, targetColor As Color, threshold As Integer) As Boolean
        Dim a As Byte = CByte((pixelArgb >> 24) And &HFF)

        If a = 0 AndAlso targetColor.A = 0 Then Return True

        If threshold = 0 Then Return pixelArgb = targetColor.ToArgb()

        Dim r As Byte = CByte((pixelArgb >> 16) And &HFF)
        Dim g As Byte = CByte((pixelArgb >> 8) And &HFF)
        Dim b As Byte = CByte(pixelArgb And &HFF)

        Return Math.Abs(CInt(r) - CInt(targetColor.R)) <= threshold AndAlso
           Math.Abs(CInt(g) - CInt(targetColor.G)) <= threshold AndAlso
           Math.Abs(CInt(b) - CInt(targetColor.B)) <= threshold AndAlso
           Math.Abs(CInt(a) - CInt(targetColor.A)) <= threshold
    End Function

    ' Region the shape actually covers, used to clip the ReplaceMode preview so
    ' only its own pixels replace the canvas (no rectangle of double-composited
    ' pixels around it).
    Private Function GetPreviewClipPath() As GraphicsPath
        If CurrentTool = ToolType.Rectangle AndAlso
           CurrentShapeFill = ShapeFillMode.OutlineOnly Then
            Dim rect As Rectangle = GetShapeRectangle(shapeStartPoint, shapeEndPoint)
            Dim radius As Integer = GetEffectiveRectangleRoundness(rect)
            If radius > 0 Then Return GetRoundedRectangleOutlinePath(rect, radius, BrushSize)
        End If

        Dim base As New GraphicsPath()

        If CurrentTool = ToolType.Triangle AndAlso triangleState = 1 Then
            base.AddLine(triA, triB)
        ElseIf CurrentTool = ToolType.Curve AndAlso curveState = 1 Then
            base.AddLine(curveStart, curveEnd)
        Else
            Select Case CurrentTool
                Case ToolType.Line
                    base.AddLine(shapeStartPoint, shapeEndPoint)
                Case ToolType.Rectangle
                    Dim rect As Rectangle = GetShapeRectangle(shapeStartPoint, shapeEndPoint)
                    If GetEffectiveRectangleRoundness(rect) = 0 Then
                        base.AddRectangle(rect)
                    Else
                        base.AddPath(GetRectanglePathWithRoundedCorners(rect, GetEffectiveRectangleRoundness(rect)), False)
                    End If
                Case ToolType.Ellipse
                    base.AddEllipse(GetShapeRectangle(shapeStartPoint, shapeEndPoint))
                Case ToolType.Triangle
                    base.AddPolygon(New PointF() {
                        New PointF(triA.X, triA.Y),
                        New PointF(triB.X, triB.Y),
                        New PointF(triC.X, triC.Y)
                    })
                Case ToolType.Hexagon, ToolType.Star
                    Dim r As Rectangle = GetShapeRectangle(shapeStartPoint, shapeEndPoint)
                    If CurrentTool = ToolType.Hexagon Then
                        base.AddPolygon(GetPolygonPoints(r, 6))
                    Else
                        base.AddPolygon(GetStarPoints(r, 5))
                    End If
                Case ToolType.Curve
                    base.AddBezier(curveStart, curveControl1, curveControl2, curveEnd)
            End Select
        End If

        Dim result As New GraphicsPath()
        Using p As New Pen(Color.Black, Math.Max(1.0F, CSng(BrushSize)))
            If CurrentShapeFill = ShapeFillMode.OutlineOnly Then
                result.AddPath(base, False)
                result.Widen(p)
            Else
                result.AddPath(base, False)
            End If
        End Using
        base.Dispose()
        Return result
    End Function

    Private Function PrepareShapePreview(bounds As Rectangle, ByRef pg As Graphics) As Bitmap
        Dim w As Integer = Math.Max(1, bounds.Width)
        Dim h As Integer = Math.Max(1, bounds.Height)
        If shapePreviewBitmap Is Nothing OrElse shapePreviewBitmap.Width <> w OrElse shapePreviewBitmap.Height <> h Then
            If shapePreviewBitmap IsNot Nothing Then shapePreviewBitmap.Dispose()
            shapePreviewBitmap = New Bitmap(w, h, PixelFormat.Format32bppArgb)
        End If

        pg = Graphics.FromImage(shapePreviewBitmap)
        pg.CompositingMode = CompositingMode.SourceCopy
        pg.Clear(Color.Transparent)
        pg.InterpolationMode = InterpolationMode.NearestNeighbor
        pg.SmoothingMode = SmoothingMode.None
        pg.PixelOffsetMode = PixelOffsetMode.Half
        pg.TranslateTransform(-bounds.X, -bounds.Y)
        Return shapePreviewBitmap
    End Function

    Private Sub picCanvas_Paint(sender As Object, e As PaintEventArgs) Handles picCanvas.Paint
        If canvasBitmap Is Nothing Then Exit Sub

        SyncLock canvasLock
            Dim g As Graphics = e.Graphics
            g.SetClip(e.ClipRectangle)

            g.InterpolationMode = InterpolationMode.NearestNeighbor
            g.PixelOffsetMode = PixelOffsetMode.Half
            g.SmoothingMode = SmoothingMode.None

            Dim visibleLeft As Integer = Math.Max(0, CInt(Math.Floor(-panOffset.X / zoomFactor)))
            Dim visibleRight As Integer = Math.Min(canvasBitmap.Width, CInt(Math.Ceiling((picCanvas.Width - panOffset.X) / zoomFactor)))
            Dim visibleTop As Integer = Math.Max(0, CInt(Math.Floor(-panOffset.Y / zoomFactor)))
            Dim visibleBottom As Integer = Math.Min(canvasBitmap.Height, CInt(Math.Ceiling((picCanvas.Height - panOffset.Y) / zoomFactor)))

            Dim srcW As Integer = Math.Max(1, visibleRight - visibleLeft)
            Dim srcH As Integer = Math.Max(1, visibleBottom - visibleTop)

            Dim renderPan As PointF = GetRenderPanOffset()
            Dim renderPanX As Single = renderPan.X
            Dim renderPanY As Single = renderPan.Y

            Dim visibleScreenRect As New RectangleF(
            renderPanX + (visibleLeft * zoomFactor),
            renderPanY + (visibleTop * zoomFactor),
            srcW * zoomFactor,
            srcH * zoomFactor
        )

            g.FillRectangle(checkerBrush, visibleScreenRect)

            If ShowLastFrameAsBackground Then
                DrawPreviousFrameBackground(g, visibleLeft, visibleTop, visibleRight, visibleBottom, renderPanX, renderPanY)
            End If

            Dim srcRect As New Rectangle(visibleLeft, visibleTop, srcW, srcH)

            Dim oldClip As Region = g.Clip.Clone()
            If floatingBuffer IsNot Nothing AndAlso IsReplaceMode Then
                Dim floatScreenRect As New Rectangle(
                renderPanX + (floatingBounds.X * zoomFactor),
                renderPanY + (floatingBounds.Y * zoomFactor),
                floatingBounds.Width * zoomFactor,
                floatingBounds.Height * zoomFactor
            )
                g.ExcludeClip(floatScreenRect)
            End If

            g.DrawImage(canvasBitmap, visibleScreenRect, srcRect, GraphicsUnit.Pixel)
            g.Clip = oldClip
            oldClip.Dispose()

            Dim state As GraphicsState = g.Save()
            g.TranslateTransform(renderPanX, renderPanY)
            g.ScaleTransform(zoomFactor, zoomFactor)

            g.IntersectClip(New Rectangle(0, 0, canvasBitmap.Width, canvasBitmap.Height))

            If ShowGrid AndAlso zoomFactor >= GridMinZoom Then
                Using gridPen As New Pen(GridColor, GridLineWidth / zoomFactor)
                    For x As Integer = visibleLeft To visibleRight
                        g.DrawLine(gridPen, x, visibleTop, x, visibleBottom)
                    Next
                    For y As Integer = visibleTop To visibleBottom
                        g.DrawLine(gridPen, visibleLeft, y, visibleRight, y)
                    Next
                End Using
            End If

            ' Show the gradient stroke live while drawing, just like the pencil.
            If isDrawing AndAlso gradientStrokeBmp IsNot Nothing Then
                Dim oldComposite As CompositingMode = g.CompositingMode
                g.CompositingMode = If(IsReplaceMode, CompositingMode.SourceCopy, CompositingMode.SourceOver)
                g.DrawImage(gradientStrokeBmp, 0, 0)
                g.CompositingMode = oldComposite
            End If

            If floatingBuffer IsNot Nothing Then
                g.DrawImage(floatingBuffer, floatingBounds)
            End If

            If brushMaskBmp IsNot Nothing Then
                g.DrawImage(brushMaskBmp, 0, 0)
            End If

            If ActiveText IsNot Nothing Then
                Dim fmt As New StringFormat()
                fmt.Alignment = ActiveTextAlignment
                Dim textBounds As RectangleF = GetTextCanvasBounds(ActiveText)

                If Not TextTransparentBackground Then
                    Using bgBrush As New SolidBrush(ActiveText.BackColor)
                        g.FillRectangle(bgBrush, textBounds)
                    End Using
                End If

                Using b As New SolidBrush(ActiveText.TextColor)
                    g.DrawString(ActiveText.GetFormattedText(), ActiveText.TextFont, b, ActiveText.Position, fmt)
                End Using
            End If

            If (isDrawing AndAlso CurrentTool <> ToolType.Pencil AndAlso CurrentTool <> ToolType.Eraser AndAlso CurrentTool <> ToolType.SprayPaint AndAlso CurrentTool <> ToolType.GradientBrush AndAlso CurrentTool <> ToolType.GradientRay AndAlso Not IsSelectionTool(CurrentTool)) OrElse (CurrentTool = ToolType.Curve AndAlso curveState > 0 AndAlso isDrawing) Then
                Dim margin As Integer = BrushSize + 4
                Dim bounds As Rectangle

                If CurrentTool = ToolType.Triangle AndAlso triangleState > 0 Then
                    Dim pts As New List(Of Point) From {triA, triB, triC}
                    Dim minX As Integer = pts.Min(Function(p) p.X) - margin
                    Dim minY As Integer = pts.Min(Function(p) p.Y) - margin
                    Dim maxX As Integer = pts.Max(Function(p) p.X) + margin
                    Dim maxY As Integer = pts.Max(Function(p) p.Y) + margin
                    bounds = New Rectangle(minX, minY, maxX - minX, maxY - minY)
                ElseIf CurrentTool = ToolType.Curve AndAlso curveState > 0 Then
                    Dim pts As New List(Of Point) From {curveStart, curveEnd, curveControl1, curveControl2}
                    Dim minX As Integer = pts.Min(Function(p) p.X) - margin
                    Dim minY As Integer = pts.Min(Function(p) p.Y) - margin
                    Dim maxX As Integer = pts.Max(Function(p) p.X) + margin
                    Dim maxY As Integer = pts.Max(Function(p) p.Y) + margin
                    bounds = New Rectangle(minX, minY, maxX - minX, maxY - minY)
                Else
                    bounds = Rectangle.Inflate(GetShapeRectangle(shapeStartPoint, shapeEndPoint), margin, margin)
                End If

                If bounds.Width > 0 AndAlso bounds.Height > 0 Then
                    Dim pg As Graphics = Nothing
                    Dim previewBmp As Bitmap = PrepareShapePreview(bounds, pg)
                    Using pg
                        If CurrentTool = ToolType.Triangle AndAlso triangleState > 0 Then
                            If triangleState = 1 Then
                                DrawBrushLineInto(pg, triA, triB)
                            Else
                                DrawTriangleInto(pg)
                            End If
                        ElseIf CurrentTool = ToolType.Curve AndAlso curveState > 0 Then
                            DrawCurveInto(pg, curveState = 2)
                        Else
                            DrawShapeInto(pg, GetShapeRectangle(shapeStartPoint, shapeEndPoint))
                        End If
                    End Using

                    ' g is still translated/scaled into canvas space here, so the
                    ' destination must be canvas coordinates, not screen pixels.
                    Dim destRect As New RectangleF(bounds.X, bounds.Y, bounds.Width, bounds.Height)
                    Dim previewSrcRect As New Rectangle(0, 0, previewBmp.Width, previewBmp.Height)
                    Dim previewState As GraphicsState = g.Save()
                    If IsReplaceMode Then
                        Using clipPath As GraphicsPath = GetPreviewClipPath()
                            Using clipRegion As New Region(clipPath)
                                g.IntersectClip(clipRegion)
                            End Using
                            g.CompositingMode = CompositingMode.SourceCopy
                            g.DrawImage(previewBmp, destRect, previewSrcRect, GraphicsUnit.Pixel)
                        End Using
                    Else
                        g.DrawImage(previewBmp, destRect, previewSrcRect, GraphicsUnit.Pixel)
                    End If
                    g.Restore(previewState)
                End If
            End If

            Dim validSelection As Boolean = SelectionPathIsValid()
            If Not validSelection AndAlso SelectionPath.PointCount > 0 Then SelectionPath.Reset()

            If validSelection OrElse floatingBuffer IsNot Nothing OrElse ActiveText IsNot Nothing Then
                Dim penWidth As Single = SelectionPenWidth()
                Using pBlack As New Pen(Color.Black, penWidth), pWhite As New Pen(Color.White, penWidth)
                    pWhite.DashPattern = New Single() {4.0F, 4.0F}
                    pWhite.DashOffset = dashOffset

                    If validSelection Then
                        Try
                            g.DrawPath(pBlack, SelectionPath)
                            g.DrawPath(pWhite, SelectionPath)
                        Catch ex As Exception
                            ' Dashed pens under extreme zoom can make GDI+ fail.
                            ' A plain outline still shows the selection safely.
                            Try
                                Using solidWhite As New Pen(Color.White, penWidth)
                                    g.DrawPath(solidWhite, SelectionPath)
                                End Using
                            Catch
                            End Try
                        End Try
                    End If

                    Dim selBounds As Rectangle = If(floatingBuffer IsNot Nothing, floatingBounds, If(SelectionPath.PointCount > 0, Rectangle.Round(SelectionPath.GetBounds()), Rectangle.Empty))
                    If Not selBounds.IsEmpty Then
                        Dim handleSize As Single = 8.0F / zoomFactor
                        If handleSize < 2.0F Then handleSize = 2.0F
                        Dim half As Single = handleSize / 2.0F

                        Dim handless() As PointF = {
                        New PointF(selBounds.Left, selBounds.Top),
                        New PointF(selBounds.Right, selBounds.Top),
                        New PointF(selBounds.Left, selBounds.Bottom),
                        New PointF(selBounds.Right, selBounds.Bottom)
                    }

                        Using hBrush As New SolidBrush(Color.White), hPen As New Pen(Color.Black, penWidth)
                            For Each hPt In handless
                                Dim hRect As New RectangleF(hPt.X - half, hPt.Y - half, handleSize, handleSize)
                                g.FillRectangle(hBrush, hRect)
                                g.DrawRectangle(hPen, hRect.X, hRect.Y, hRect.Width, hRect.Height)
                            Next
                        End Using

                        ' Rotation handle: drag the circle above the top edge to rotate.
                        If ActiveText Is Nothing Then
                            Dim rotCenter As PointF = GetRotationHandleCenter(selBounds)
                            Dim topCenter As New PointF(selBounds.Left + selBounds.Width / 2.0F, selBounds.Top)
                            Using linePen As New Pen(Color.Black, penWidth)
                                g.DrawLine(linePen, topCenter, rotCenter)
                            End Using
                            Dim r As Single = Math.Max(4.0F / zoomFactor, handleSize * 0.75F)
                            Using rotBrush As New SolidBrush(Color.White), rotPen As New Pen(Color.Black, penWidth)
                                g.FillEllipse(rotBrush, rotCenter.X - r, rotCenter.Y - r, r * 2.0F, r * 2.0F)
                                g.DrawEllipse(rotPen, rotCenter.X - r, rotCenter.Y - r, r * 2.0F, r * 2.0F)
                            End Using
                        End If
                    End If
                End Using
            End If

            g.Restore(state)
        End SyncLock
    End Sub

    Public Sub MirrorHorizontal()
        If isBusy Then Return
        BeginBusy("Please Wait... Mirroring")
        Try
            If floatingBuffer IsNot Nothing Then
                floatingBuffer.RotateFlip(RotateFlipType.RotateNoneFlipX)
                If originalFloatingBuffer IsNot Nothing Then originalFloatingBuffer.Dispose()
                originalFloatingBuffer = DirectCast(floatingBuffer.Clone(), Bitmap)
                ResetAngleControl()
            Else
                canvasBitmap.RotateFlip(RotateFlipType.RotateNoneFlipX)
                RecreateGraphicsContext()
                SaveUndoState("Flip Horizontal")
            End If
            picCanvas.Invalidate()
        Finally
            EndBusy()
        End Try
    End Sub

    Public Sub MirrorVertical()
        If isBusy Then Return
        BeginBusy("Please Wait... Mirroring")
        Try
            If floatingBuffer IsNot Nothing Then
                floatingBuffer.RotateFlip(RotateFlipType.RotateNoneFlipY)
                If originalFloatingBuffer IsNot Nothing Then originalFloatingBuffer.Dispose()
                originalFloatingBuffer = DirectCast(floatingBuffer.Clone(), Bitmap)
                ResetAngleControl()
            Else
                canvasBitmap.RotateFlip(RotateFlipType.RotateNoneFlipY)
                RecreateGraphicsContext()
                SaveUndoState("Flip Vertical")
            End If
            picCanvas.Invalidate()
        Finally
            EndBusy()
        End Try
    End Sub

    Private Function GetNonTransparentBounds(bmp As Bitmap) As Rectangle
        Dim w As Integer = bmp.Width
        Dim h As Integer = bmp.Height
        Dim rect As New Rectangle(0, 0, w, h)
        Dim bmpData As BitmapData = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb)
        Dim pixels(w * h - 1) As Integer
        Marshal.Copy(bmpData.Scan0, pixels, 0, pixels.Length)
        bmp.UnlockBits(bmpData)

        Dim minX As Integer = w, minY As Integer = h
        Dim maxX As Integer = -1, maxY As Integer = -1

        For y As Integer = 0 To h - 1
            Dim rowOffset As Integer = y * w
            For x As Integer = 0 To w - 1
                If (pixels(rowOffset + x) And &HFF000000) <> 0 Then
                    If x < minX Then minX = x
                    If x > maxX Then maxX = x
                    If y < minY Then minY = y
                    If y > maxY Then maxY = y
                End If
            Next
        Next

        If maxX < minX OrElse maxY < minY Then
            Return Rectangle.Empty
        End If

        Return New Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1)
    End Function

    Public Sub CropCanvas()
        If isBusy Then Return
        Dim bounds As Rectangle
        If floatingBuffer IsNot Nothing Then
            bounds = floatingBounds
        ElseIf SelectionPath.PointCount > 0 Then
            bounds = Rectangle.Round(SelectionPath.GetBounds())
        Else
            bounds = GetNonTransparentBounds(canvasBitmap)
        End If

        bounds = Rectangle.Intersect(bounds, New Rectangle(0, 0, canvasBitmap.Width, canvasBitmap.Height))
        If bounds.Width <= 0 OrElse bounds.Height <= 0 Then Return

        BeginBusy("Please Wait... Cropping Canvas")
        Try
            CommitFloatingBuffer()

            Dim cropped As Bitmap = New Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb)
            Try
                Using g As Graphics = Graphics.FromImage(cropped)
                    g.CompositingMode = CompositingMode.SourceCopy
                    g.InterpolationMode = InterpolationMode.NearestNeighbor
                    g.PixelOffsetMode = PixelOffsetMode.Half
                    If SelectionPath.PointCount > 0 Then
                        Using selectionClip As GraphicsPath = DirectCast(SelectionPath.Clone(), GraphicsPath)
                            Using transform As New Matrix()
                                transform.Translate(-bounds.X, -bounds.Y)
                                selectionClip.Transform(transform)
                            End Using
                            g.SetClip(selectionClip)
                            g.DrawImage(canvasBitmap, New Rectangle(0, 0, bounds.Width, bounds.Height), bounds, GraphicsUnit.Pixel)
                        End Using
                    Else
                        g.DrawImage(canvasBitmap, New Rectangle(0, 0, bounds.Width, bounds.Height), bounds, GraphicsUnit.Pixel)
                    End If
                End Using

                canvasBitmap.Dispose()
                canvasBitmap = cropped
                cropped = Nothing
            Finally
                If cropped IsNot Nothing Then cropped.Dispose()
            End Try

            RecreateGraphicsContext()
            SelectionPath.Reset()
            SaveUndoState("Crop Canvas")
            UpdateScrollbars()
            picCanvas.Invalidate()
        Finally
            EndBusy()
        End Try
    End Sub

    Public Sub ShowScaleDialog()
        If isBusy Then Return
        Dim curW As Integer = If(floatingBuffer IsNot Nothing, floatingBounds.Width, canvasBitmap.Width)
        Dim curH As Integer = If(floatingBuffer IsNot Nothing, floatingBounds.Height, canvasBitmap.Height)

        Using dlg As New ScaleDialog(curW, curH)
            If dlg.ShowDialog(Me) = DialogResult.OK Then
                ApplyScale(dlg.TargetWidth, dlg.TargetHeight)
            End If
        End Using
    End Sub

    Public Sub ShowEditResolutionDialog()
        If isBusy OrElse canvasBitmap Is Nothing Then Return
        Using dlg As New EditResolutionDialog(canvasBitmap.Width, canvasBitmap.Height)
            If dlg.ShowDialog(Me) = DialogResult.OK Then
                ApplyEditResolution(dlg.TargetWidth, dlg.TargetHeight, dlg.CenterImage, dlg.StretchToFit)
            End If
        End Using
    End Sub

    Public Sub ShowGlowDialog()
        If isBusy OrElse canvasBitmap Is Nothing Then Return
        Using dlg As New GlowDialog()
            If dlg.ShowDialog(Me) = DialogResult.OK Then
                ApplyGlowEffect(dlg.GlowColor, dlg.GlowAlpha, dlg.GlowRadius, dlg.ApplyInside)
            End If
        End Using
    End Sub

    Public Sub ShowOutlineDialog()
        If isBusy OrElse canvasBitmap Is Nothing Then Return
        Using dlg As New OutlineDialog()
            If dlg.ShowDialog(Me) = DialogResult.OK Then
                ApplyOutlineEffect(dlg.OutlineColor, dlg.OutlineStrength, dlg.OutlineOpacity,
                                   dlg.ApplyInside, dlg.RoundedCorners)
            End If
        End Using
    End Sub

    Public Sub ShowGradientFillDialog()
        If isBusy OrElse canvasBitmap Is Nothing Then Return
        Using dlg As New GradientFillDialog()
            If dlg.ShowDialog(Me) = DialogResult.OK Then
                ApplyGradientFillEffect(dlg.GradientColor1, dlg.GradientColor2,
                                        dlg.GradientMode, dlg.ReplaceBehind)
            End If
        End Using
    End Sub

    ' Rasterizes the current selection into a per-pixel mask. The path can be a
    ' rectangle, lasso, brush or magic wand shape, so IsVisible on every pixel
    ' would be needlessly slow for large canvases.
    Private Function BuildSelectionMask(width As Integer, height As Integer) As Boolean()
        Dim mask(width * height - 1) As Boolean
        If SelectionPath.PointCount = 0 Then Return mask

        Using maskBitmap As New Bitmap(width, height, PixelFormat.Format32bppArgb)
            Using g As Graphics = Graphics.FromImage(maskBitmap)
                g.SmoothingMode = SmoothingMode.None
                g.Clear(Color.Transparent)
                g.FillPath(Brushes.Black, SelectionPath)
            End Using

            Dim rect As New Rectangle(0, 0, width, height)
            Dim data As BitmapData = maskBitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb)
            Dim pixels(width * height - 1) As Integer
            Try
                Marshal.Copy(data.Scan0, pixels, 0, pixels.Length)
            Finally
                maskBitmap.UnlockBits(data)
            End Try

            For i As Integer = 0 To mask.Length - 1
                mask(i) = ((pixels(i) >> 24) And &HFF) > 0
            Next
        End Using
        Return mask
    End Function

    Private Async Sub ApplyGlowEffect(glowColor As Color, alpha As Integer, radius As Integer, inside As Boolean)
        If isBusy OrElse canvasBitmap Is Nothing OrElse alpha <= 0 Then Return
        BeginBusy("Please Wait... Applying Glow")
        Try
            If ActiveText IsNot Nothing Then CommitActiveTextToCanvas()
            If floatingBuffer IsNot Nothing Then CommitFloatingBuffer()

            Dim w As Integer = canvasBitmap.Width
            Dim h As Integer = canvasBitmap.Height
            Dim mask As Boolean() = Nothing
            If SelectionPath.PointCount > 0 Then mask = BuildSelectionMask(w, h)

            Await Task.Run(Sub()
                               SyncLock canvasLock
                                   If mask Is Nothing Then
                                       GlowEffect.ApplyGlow(canvasBitmap, glowColor, alpha, radius, inside)
                                   Else
                                       GlowEffect.ApplyGlow(canvasBitmap, glowColor, alpha, radius, inside,
                                                            Function(x As Integer, y As Integer) mask(y * w + x))
                                   End If
                               End SyncLock
                           End Sub)
            SaveUndoState("Glow")
        Finally
            EndBusy()
            picCanvas.Invalidate()
        End Try
    End Sub

    Private Async Sub ApplyOutlineEffect(outlineColor As Color, strength As Integer, opacity As Integer,
                                         inside As Boolean, rounded As Boolean)
        If isBusy OrElse canvasBitmap Is Nothing OrElse opacity <= 0 OrElse strength <= 0 Then Return
        BeginBusy("Please Wait... Applying Outline")
        Try
            If ActiveText IsNot Nothing Then CommitActiveTextToCanvas()
            If floatingBuffer IsNot Nothing Then CommitFloatingBuffer()

            Dim w As Integer = canvasBitmap.Width
            Dim h As Integer = canvasBitmap.Height
            Dim mask As Boolean() = Nothing
            If SelectionPath.PointCount > 0 Then mask = BuildSelectionMask(w, h)

            Await Task.Run(Sub()
                               SyncLock canvasLock
                                   If mask Is Nothing Then
                                       OutlineEffect.ApplyOutline(canvasBitmap, outlineColor, strength, opacity, inside, rounded)
                                   Else
                                       OutlineEffect.ApplyOutline(canvasBitmap, outlineColor, strength, opacity, inside, rounded,
                                                                  Function(x As Integer, y As Integer) mask(y * w + x))
                                   End If
                               End SyncLock
                           End Sub)
            SaveUndoState("Outline")
        Finally
            EndBusy()
            picCanvas.Invalidate()
        End Try
    End Sub

    Private Async Sub ApplyGradientFillEffect(color1 As Color, color2 As Color,
                                              mode As GradientFillMode, replaceBehind As Boolean)
        If isBusy OrElse canvasBitmap Is Nothing Then Return
        BeginBusy("Please Wait... Applying Gradient")
        Try
            If ActiveText IsNot Nothing Then CommitActiveTextToCanvas()
            If floatingBuffer IsNot Nothing Then CommitFloatingBuffer()

            Dim w As Integer = canvasBitmap.Width
            Dim h As Integer = canvasBitmap.Height
            Dim mask As Boolean() = Nothing
            If SelectionPath.PointCount > 0 Then mask = BuildSelectionMask(w, h)

            Await Task.Run(Sub()
                               SyncLock canvasLock
                                   If mask Is Nothing Then
                                       GradientEffect.ApplyGradient(canvasBitmap, color1, color2, mode, replaceBehind)
                                   Else
                                       GradientEffect.ApplyGradient(canvasBitmap, color1, color2, mode, replaceBehind,
                                                                    Function(x As Integer, y As Integer) mask(y * w + x))
                                   End If
                               End SyncLock
                           End Sub)
            SaveUndoState("Gradient Fill")
        Finally
            EndBusy()
            picCanvas.Invalidate()
        End Try
    End Sub

    Private Sub ApplyEditResolution(newWidth As Integer, newHeight As Integer, centerImage As Boolean, stretchToFit As Boolean)
        If isBusy OrElse canvasBitmap Is Nothing OrElse newWidth <= 0 OrElse newHeight <= 0 Then Return
        If newWidth = canvasBitmap.Width AndAlso newHeight = canvasBitmap.Height Then Return

        BeginBusy("Please Wait... Editing Resolution")
        Try
            If ActiveText IsNot Nothing Then CommitActiveTextToCanvas()
            If floatingBuffer IsNot Nothing Then CommitFloatingBuffer()
            SelectionPath.Reset()

            Dim oldWidth As Integer = canvasBitmap.Width
            Dim oldHeight As Integer = canvasBitmap.Height
            Dim resized As New Bitmap(newWidth, newHeight, PixelFormat.Format32bppArgb)
            Try
                Using g As Graphics = Graphics.FromImage(resized)
                    g.CompositingMode = CompositingMode.SourceCopy
                    g.Clear(Color.Transparent)
                    g.InterpolationMode = InterpolationMode.NearestNeighbor
                    g.PixelOffsetMode = PixelOffsetMode.Half

                    If stretchToFit Then
                        g.DrawImage(canvasBitmap, New Rectangle(0, 0, newWidth, newHeight),
                                    New Rectangle(0, 0, oldWidth, oldHeight), GraphicsUnit.Pixel)
                    Else
                        Dim x As Integer = If(centerImage, (newWidth - oldWidth) \ 2, 0)
                        Dim y As Integer = If(centerImage, (newHeight - oldHeight) \ 2, 0)
                        g.DrawImage(canvasBitmap, New Rectangle(x, y, oldWidth, oldHeight),
                                    New Rectangle(0, 0, oldWidth, oldHeight), GraphicsUnit.Pixel)
                    End If
                End Using

                canvasBitmap.Dispose()
                canvasBitmap = resized
                resized = Nothing
            Finally
                If resized IsNot Nothing Then resized.Dispose()
            End Try

            RecreateGraphicsContext()
            SaveUndoState("Edit Resolution")
            ClampPanOffset()
            UpdateScrollbars()
            UpdateClipboardButtons()
            picCanvas.Invalidate()
        Finally
            EndBusy()
        End Try
    End Sub

    Private Sub ApplyScale(newW As Integer, newH As Integer)
        If newW <= 0 OrElse newH <= 0 OrElse isBusy Then Return

        BeginBusy("Please Wait... Scaling Image")
        Try
            If floatingBuffer IsNot Nothing Then
                floatingBounds.Width = newW
                floatingBounds.Height = newH
                selectionSourceSize = New Size(newW, newH)
                UpdateFloatingBufferFromOriginal()

                SelectionPath.Reset()
                SelectionPath.AddRectangle(floatingBounds)
            Else
                Dim scaled As New Bitmap(canvasBitmap.Width, canvasBitmap.Height, PixelFormat.Format32bppArgb)
                Using g As Graphics = Graphics.FromImage(scaled)
                    g.CompositingMode = CompositingMode.SourceCopy
                    g.InterpolationMode = InterpolationMode.NearestNeighbor
                    g.DrawImage(canvasBitmap, 0, 0, newW, newH)
                End Using

                canvasBitmap.Dispose()
                canvasBitmap = scaled
                RecreateGraphicsContext()
                SaveUndoState("Scale Image")
                UpdateScrollbars()
            End If
            picCanvas.Invalidate()
        Finally
            EndBusy()
        End Try
    End Sub

    Public Sub ShowSkewDialog()
        If isBusy Then Return
        Using dlg As New SkewDialog()
            If dlg.ShowDialog(Me) = DialogResult.OK Then
                ApplySkew(dlg.ShearX, dlg.ShearY, dlg.WrapAroundEdges)
            End If
        End Using
    End Sub

    Private Sub ApplySkew(shearX As Single, shearY As Single, wrapAroundEdges As Boolean)
        If isBusy Then Return
        BeginBusy("Please Wait... Skewing Canvas")
        Try
            If floatingBuffer IsNot Nothing Then
                Dim srcW As Integer = floatingBuffer.Width
                Dim srcH As Integer = floatingBuffer.Height
                Dim transformed As New Bitmap(srcW, srcH, PixelFormat.Format32bppArgb)

                DrawSkewedImage(floatingBuffer, transformed, shearX, shearY, wrapAroundEdges)

                floatingBuffer.Dispose()
                floatingBuffer = transformed
                If originalFloatingBuffer IsNot Nothing Then originalFloatingBuffer.Dispose()
                originalFloatingBuffer = DirectCast(floatingBuffer.Clone(), Bitmap)

                ResetAngleControl()
            Else
                Dim srcW As Integer = canvasBitmap.Width
                Dim srcH As Integer = canvasBitmap.Height
                Dim transformed As New Bitmap(srcW, srcH, PixelFormat.Format32bppArgb)

                DrawSkewedImage(canvasBitmap, transformed, shearX, shearY, wrapAroundEdges)

                canvasBitmap.Dispose()
                canvasBitmap = transformed
                RecreateGraphicsContext()
                SaveUndoState("Skew")
            End If
            picCanvas.Invalidate()
        Finally
            EndBusy()
        End Try
    End Sub

    Private Sub DrawSkewedImage(source As Image, target As Bitmap, shearX As Single, shearY As Single, wrapAroundEdges As Boolean)
        Using g As Graphics = Graphics.FromImage(target)
            g.CompositingMode = CompositingMode.SourceCopy
            g.Clear(Color.Transparent)
            g.InterpolationMode = InterpolationMode.NearestNeighbor
            g.PixelOffsetMode = PixelOffsetMode.Half

            If wrapAroundEdges Then
                Using brush As New TextureBrush(source)
                    brush.WrapMode = WrapMode.Tile
                    Using transform As New Matrix()
                        transform.Shear(shearX, shearY)
                        brush.Transform = transform
                    End Using
                    g.FillRectangle(brush, 0, 0, target.Width, target.Height)
                End Using
            Else
                Using transform As New Matrix()
                    transform.Shear(shearX, shearY)
                    g.Transform = transform
                    g.DrawImage(source, New Rectangle(0, 0, target.Width, target.Height))
                End Using
            End If
        End Using
    End Sub

    Public Sub ShowShiftDialog()
        If isBusy Then Return
        Using dlg As New ShiftDialog()
            If dlg.ShowDialog(Me) = DialogResult.OK Then
                ApplyShift(dlg.ShiftX, dlg.ShiftY)
            End If
        End Using
    End Sub

    Private Sub ApplyShift(shiftX As Integer, shiftY As Integer)
        If isBusy Then Return
        BeginBusy("Please Wait... Shifting Canvas")
        Try
            If floatingBuffer IsNot Nothing Then
                floatingBounds.Offset(shiftX, shiftY)
                Using mat As New Matrix()
                    mat.Translate(shiftX, shiftY)
                    SelectionPath.Transform(mat)
                End Using
            Else
                SaveUndoState()
                Dim srcW As Integer = canvasBitmap.Width
                Dim srcH As Integer = canvasBitmap.Height

                Dim normX As Integer = (shiftX Mod srcW + srcW) Mod srcW
                Dim normY As Integer = (shiftY Mod srcH + srcH) Mod srcH

                Dim shifted As New Bitmap(srcW, srcH, PixelFormat.Format32bppArgb)

                Using g As Graphics = Graphics.FromImage(shifted)
                    g.CompositingMode = CompositingMode.SourceCopy
                    g.InterpolationMode = InterpolationMode.NearestNeighbor

                    Using tb As New TextureBrush(canvasBitmap)
                        tb.WrapMode = WrapMode.Tile
                        tb.TranslateTransform(normX, normY)
                        g.FillRectangle(tb, 0, 0, srcW, srcH)
                    End Using
                End Using

                SyncLock canvasLock
                    canvasBitmap.Dispose()
                    canvasBitmap = shifted
                End SyncLock
            End If
            picCanvas.Invalidate()
        Finally
            EndBusy()
        End Try
    End Sub

    Private Sub MirrorHorizontalToolStripMenuItem_Click(sender As Object, e As EventArgs) Handles MirrorHorizontalToolStripMenuItem.Click
        MirrorHorizontal()
    End Sub

    Private Sub MirrorVerticalToolStripMenuItem_Click(sender As Object, e As EventArgs) Handles MirrorVerticalToolStripMenuItem.Click
        MirrorVertical()
    End Sub

    Private Sub CropToolStripMenuItem_Click(sender As Object, e As EventArgs) Handles CropToolStripMenuItem.Click
        CropCanvas()
    End Sub

    Private Sub RotateToolStripMenuItem_Click(sender As Object, e As EventArgs) Handles RotateToolStripMenuItem.Click
        If isBusy Then Return
        Using dialog As New RotateDialog()
            If dialog.ShowDialog(Me) = DialogResult.OK Then
                ApplyCanvasRotation(dialog.AngleDegrees)
            End If
        End Using
    End Sub

    Private Sub ApplyCanvasRotation(angleDegrees As Single)
        If isBusy OrElse canvasBitmap Is Nothing Then Return

        Dim normalizedAngle As Single = angleDegrees Mod 360.0F
        If normalizedAngle < 0.0F Then normalizedAngle += 360.0F
        If normalizedAngle = 0.0F Then Return

        BeginBusy("Please Wait... Rotating Image")
        Try
            If ActiveText IsNot Nothing Then CommitActiveTextToCanvas()
            If floatingBuffer IsNot Nothing Then CommitFloatingBuffer()
            SelectionPath.Reset()

            Dim rotated As New Bitmap(canvasBitmap.Width, canvasBitmap.Height, PixelFormat.Format32bppArgb)
            Try
                Using g As Graphics = Graphics.FromImage(rotated)
                    g.CompositingMode = CompositingMode.SourceCopy
                    g.Clear(Color.Transparent)
                    g.InterpolationMode = InterpolationMode.NearestNeighbor
                    g.PixelOffsetMode = PixelOffsetMode.Half
                    g.TranslateTransform(rotated.Width / 2.0F, rotated.Height / 2.0F)
                    g.RotateTransform(normalizedAngle)
                    g.DrawImage(canvasBitmap,
                                -canvasBitmap.Width / 2.0F,
                                -canvasBitmap.Height / 2.0F,
                                canvasBitmap.Width,
                                canvasBitmap.Height)
                End Using

                canvasBitmap.Dispose()
                canvasBitmap = rotated
                rotated = Nothing
            Finally
                If rotated IsNot Nothing Then rotated.Dispose()
            End Try

            RecreateGraphicsContext()
            SaveUndoState("Rotate Image")
            ClampPanOffset()
            UpdateScrollbars()
            UpdateClipboardButtons()
            picCanvas.Invalidate()
        Finally
            EndBusy()
        End Try
    End Sub

    Private Sub ScaleToolStripMenuItem_Click(sender As Object, e As EventArgs) Handles ScaleToolStripMenuItem.Click
        ShowScaleDialog()
    End Sub

    Private Sub EditResolutionToolStripMenuItem_Click(sender As Object, e As EventArgs) Handles EditResolutionToolStripMenuItem.Click
        ShowEditResolutionDialog()
    End Sub

    Private Sub SkewToolStripMenuItem_Click(sender As Object, e As EventArgs) Handles SkewToolStripMenuItem.Click
        ShowSkewDialog()
    End Sub

    Private Sub ShiftToolStripMenuItem_Click(sender As Object, e As EventArgs) Handles ShiftToolStripMenuItem.Click
        ShowShiftDialog()
    End Sub

    Private Sub GlowToolStripMenuItem_Click(sender As Object, e As EventArgs) Handles GlowToolStripMenuItem.Click
        ShowGlowDialog()
    End Sub

    Private Sub OutlineToolStripMenuItem_Click(sender As Object, e As EventArgs) Handles OutlineToolStripMenuItem.Click
        ShowOutlineDialog()
    End Sub

    Private Sub GradientFillToolStripMenuItem_Click(sender As Object, e As EventArgs) Handles GradientFillToolStripMenuItem.Click
        ShowGradientFillDialog()
    End Sub

    Private Sub NumAngle_ValueChanged(sender As Object, e As EventArgs) Handles NumAngle.ValueChanged
        If angleSlider IsNot Nothing AndAlso angleSlider.Value <> CInt(NumAngle.Value) Then
            angleSlider.Value = CInt(NumAngle.Value)
        End If
        If isUpdatingAngleControl OrElse isBusy Then Return
        selectionAngle = CSng(NumAngle.Value)
        ApplySelectionRotation(selectionAngle)
    End Sub

    Public Sub UpdateScrollbars()
        If updatingScrollbars OrElse canvasBitmap Is Nothing Then Return
        updatingScrollbars = True

        Try
            Dim maxScrollX As Integer = Math.Max(0, canvasBitmap.Width - CInt(Math.Floor(picCanvas.Width / zoomFactor)))
            Dim maxScrollY As Integer = Math.Max(0, canvasBitmap.Height - CInt(Math.Floor(picCanvas.Height / zoomFactor)))

            If MainHScroll IsNot Nothing Then
                MainHScroll.Minimum = 0
                MainHScroll.Maximum = canvasBitmap.Width
                MainHScroll.SmallChange = 1
                MainHScroll.LargeChange = Math.Max(1, CInt(Math.Floor(picCanvas.Width / zoomFactor)))

                Dim currentValX As Integer = CInt(Math.Round(-GetRenderPanOffset().X / zoomFactor))
                MainHScroll.Value = Math.Max(0, Math.Min(MainHScroll.Maximum - MainHScroll.LargeChange + 1, currentValX))
            End If

            If MainVScroll IsNot Nothing Then
                MainVScroll.Minimum = 0
                MainVScroll.Maximum = canvasBitmap.Height
                MainVScroll.SmallChange = 1
                MainVScroll.LargeChange = Math.Max(1, CInt(Math.Floor(picCanvas.Height / zoomFactor)))

                Dim currentValY As Integer = CInt(Math.Round(-GetRenderPanOffset().Y / zoomFactor))
                MainVScroll.Value = Math.Max(0, Math.Min(MainVScroll.Maximum - MainVScroll.LargeChange + 1, currentValY))
            End If
        Finally
            updatingScrollbars = False
        End Try
    End Sub

    Private Sub hScrollBar1_Scroll(sender As Object, e As ScrollEventArgs) Handles MainHScroll.Scroll
        If updatingScrollbars Then Return
        panOffset.X = -e.NewValue * zoomFactor
        ClampPanOffset()
        picCanvas.Invalidate()
    End Sub

    Private Sub vScrollBar1_Scroll(sender As Object, e As ScrollEventArgs) Handles MainVScroll.Scroll
        If updatingScrollbars Then Return
        panOffset.Y = -e.NewValue * zoomFactor
        ClampPanOffset()
        picCanvas.Invalidate()
    End Sub

    Private Sub picCanvas_Resize(sender As Object, e As EventArgs) Handles picCanvas.Resize
        ClampPanOffset()
        UpdateScrollbars()
        picCanvas.Invalidate()
    End Sub

    Private Sub ComboBox1_SelectedIndexChanged(sender As Object, e As EventArgs) Handles ComboBox1.SelectedIndexChanged
        If isBusy Then Return
        curveState = 0
        curveLineHistoryIndex = -1
        triangleState = 0
        triangleLineHistoryIndex = -1
        isDrawing = False

        Dim newTool As ToolType = DirectCast(ComboBox1.SelectedIndex, ToolType)
        ' Leaving selection tools commits the floating image, so switching to
        ' Pencil/Shapes starts a real stroke instead of moving the selection.
        If Not IsSelectionTool(newTool) Then
            If ActiveText IsNot Nothing Then CommitActiveTextToCanvas()
            If floatingBuffer IsNot Nothing OrElse SelectionPath.PointCount > 0 Then
                CommitFloatingBuffer()
                SelectionPath.Reset()
            End If
        End If

        CurrentTool = newTool
        UpdateTools()
        picCanvas.Invalidate()
    End Sub

    Private Sub OpenToolStripButton_Click(sender As Object, e As EventArgs) Handles OpenToolStripButton.Click
        OpenImageFile()
    End Sub

    Private Sub NewToolStripButton_Click(sender As Object, e As EventArgs) Handles NewToolStripButton.Click
        If isBusy OrElse canvasBitmap Is Nothing Then Return

        ' While editing a multi-frame sprite, New clears this frame instead of
        ' creating a brand new canvas (same as Ctrl+A then Delete).
        If CurrentLoadedSprite IsNot Nothing AndAlso CurrentLoadedSprite.Frames IsNot Nothing AndAlso CurrentLoadedSprite.Frames.Count > 1 Then
            SelectAll()
            DeleteSelection()
            Return
        End If

        Using dialog As New NewImageDialog(canvasBitmap.Width, canvasBitmap.Height)
            If dialog.ShowDialog(Me) <> DialogResult.OK Then Return

            If isModified Then
                Dim result As DialogResult = MessageBox.Show(
                    "Do you want to save changes to the current image?",
                    "Unsaved Changes",
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Question)
                If result = DialogResult.Yes Then
                    If Not SaveImageFile() Then Return
                ElseIf result = DialogResult.Cancel Then
                    Return
                End If
            End If

            InitCanvas(dialog.TargetWidth, dialog.TargetHeight)
        End Using
    End Sub

    Private Sub ToolStripButton4_Click(sender As Object, e As EventArgs) Handles AddImageToolStripButton.Click
        InsertImageAsSelection()
    End Sub

    Private Sub ToolStripSplitButton1_ButtonClick(sender As Object, e As EventArgs) Handles BackToolStripSplitButton.ButtonClick
        Undo()
    End Sub

    Private Sub ToolStripSplitButton2_ButtonClick(sender As Object, e As EventArgs) Handles FowardToolStripSplitButton.ButtonClick
        Redo()
    End Sub

    Private Sub ConfirmToolStripButton_Click(sender As Object, e As EventArgs) Handles ConfirmToolStripButton.Click
        closingViaConfirm = True
        Me.Close()
    End Sub

    Private Sub ShowPreviewToolStripButton_Click(sender As Object, e As EventArgs) Handles ShowPreviewToolStripButton.Click
        ShowPreviewToolStripButton.Checked = Not ShowPreviewToolStripButton.Checked
        GB_Preview.Visible = ShowPreviewToolStripButton.Checked
    End Sub

    Private Sub ShowGridToolStripButton_Click(sender As Object, e As EventArgs) Handles ShowGridToolStripButton.Click
        ShowGridToolStripButton.Checked = Not ShowGridToolStripButton.Checked
        ShowGrid = ShowGridToolStripButton.Checked
        picCanvas.Invalidate()
    End Sub

    Private Sub ShowLastFrameBackgroundToolStripMenuItem_Click(sender As Object, e As EventArgs) Handles ShowLastFrameBackgroundToolStripMenuItem.Click
        ShowLastFrameBackgroundToolStripMenuItem.Checked = Not ShowLastFrameBackgroundToolStripMenuItem.Checked
        ShowLastFrameAsBackground = ShowLastFrameBackgroundToolStripMenuItem.Checked
        rememberedShowLastFrame = ShowLastFrameAsBackground
        ClearLastFrameCache()
        picCanvas.Invalidate()
    End Sub

#Region " Color Picker "
    Private lastGridCol As Integer = -1
    Private lastGridRow As Integer = -1
    Private lastGrayCol As Integer = -1

    Private Const MainBoxSize As Integer = 27
    Private Const MainBoxY As Integer = 25
    Private Const PrimaryBoxX As Integer = 10
    Private Const SecondaryBoxX As Integer = 48

    Private Const GridCols As Integer = 6
    Private Const GridRows As Integer = 8
    Private Const CellSize As Integer = 11
    Private Const GridStartX As Integer = 10
    Private Const GridStartY As Integer = 60
    Private Const GrayOffsetY As Integer = 6

    Private Const ColorBoxDesignHeight As Integer = 298
    Private Const FavoritesOffsetY As Integer = 8
    Private Const MaxFavorites As Integer = 6

    Private ReadOnly favoriteColors As New List(Of Color)()

    Private colorContextMenu As ContextMenuStrip = Nothing
    Private mnuCopyHex As ToolStripMenuItem = Nothing
    Private mnuAddFavorite As ToolStripMenuItem = Nothing
    Private mnuRemoveFavorite As ToolStripMenuItem = Nothing
    Private contextColor As Color = Color.Empty
    Private contextFavoriteIndex As Integer = -1

    ' The swatches are painted from design-time pixels, so they need an explicit scale.
    ' Use the real display DPI, but never less than the group box's own WinForms scale:
    ' font-based auto-scaling alone left the palette too small on high-DPI screens.
    Private colorScale As Single = 0.0F

    Private Function ColorBoxScale() As Single
        If colorScale <= 0.0F Then
            Dim dpiScale As Single = 1.0F
            Try
                Using g As Graphics = GB_Color.CreateGraphics()
                    dpiScale = CSng(g.DpiX) / 96.0F
                End Using
            Catch ex As Exception
                dpiScale = 1.0F
            End Try

            Dim controlScale As Single = 1.0F
            If ColorBoxDesignHeight > 0 Then
                controlScale = CSng(GB_Color.Height) / CSng(ColorBoxDesignHeight)
            End If
            colorScale = Math.Max(dpiScale, controlScale)
        End If
        Return colorScale
    End Function

    Private Function ColorBoxDesignPoint(clientPt As Point) As Point
        Dim s As Single = ColorBoxScale()
        If Math.Abs(s - 1.0F) < 0.001F Then Return clientPt
        Return New Point(CInt(Math.Round(clientPt.X / s)), CInt(Math.Round(clientPt.Y / s)))
    End Function

    Private ReadOnly baseColors As Color() = {
    Color.FromArgb(&HFF, &H0, &H0),
    Color.FromArgb(&HFF, &H80, &H0),
    Color.FromArgb(&HFF, &HFF, &H0),
    Color.FromArgb(&H0, &HFF, &H0),
    Color.FromArgb(&H0, &H0, &HFF),
    Color.FromArgb(&HFF, &H0, &HFF)
}

    Private Sub GB_Color_Paint(sender As Object, e As PaintEventArgs) Handles GB_Color.Paint
        Dim g As Graphics = e.Graphics
        Dim scale As Single = ColorBoxScale()
        If Math.Abs(scale - 1.0F) >= 0.001F Then g.ScaleTransform(scale, scale)

        ' The colour boxes show the chosen colours, not the drawing opacity.
        Using primaryBrush As New SolidBrush(PrimaryColor)
            g.FillRectangle(primaryBrush, PrimaryBoxX, MainBoxY, MainBoxSize, MainBoxSize)
        End Using

        Using secondaryBrush As New SolidBrush(SecondaryColor)
            g.FillRectangle(secondaryBrush, SecondaryBoxX, MainBoxY, MainBoxSize, MainBoxSize)
        End Using

        For c As Integer = 0 To GridCols - 1
            For r As Integer = 0 To GridRows - 1
                Dim cellColor As Color = GetGridColor(c, r)
                Dim x As Integer = GridStartX + (c * CellSize)
                Dim y As Integer = GridStartY + (r * CellSize)

                Using brush As New SolidBrush(cellColor)
                    g.FillRectangle(brush, x, y, CellSize, CellSize)
                End Using
            Next
        Next

        Dim grayY As Integer = GridStartY + (GridRows * CellSize) + GrayOffsetY

        For i As Integer = 0 To GridCols - 1
            Dim grayColor As Color = GetGrayColor(i)
            Dim x As Integer = GridStartX + (i * CellSize)

            Using brush As New SolidBrush(grayColor)
                g.FillRectangle(brush, x, grayY, CellSize, CellSize)
            End Using
        Next

        ' Pinned colours live in a row just below the grayscale ramp.
        Dim favY As Integer = FavoritesRowY()
        For i As Integer = 0 To favoriteColors.Count - 1
            Dim x As Integer = GridStartX + (i * CellSize)
            Using brush As New SolidBrush(favoriteColors(i))
                g.FillRectangle(brush, x, favY, CellSize, CellSize)
            End Using
        Next
    End Sub

    Private Sub GB_Color_MouseDown(sender As Object, e As MouseEventArgs) Handles GB_Color.MouseDown
        Dim pt As Point = ColorBoxDesignPoint(e.Location)
        Dim primaryRect As New Rectangle(PrimaryBoxX, MainBoxY, MainBoxSize, MainBoxSize)
        Dim secondaryRect As New Rectangle(SecondaryBoxX, MainBoxY, MainBoxSize, MainBoxSize)

        If e.Button = MouseButtons.Middle Then
            If primaryRect.Contains(pt) Then
                ShowColorContextMenu(e.Location, PrimaryColor, -1)
                Return
            End If
            If secondaryRect.Contains(pt) Then
                ShowColorContextMenu(e.Location, SecondaryColor, -1)
                Return
            End If

            Dim menuColor As Color
            If TryGetColorAtPoint(pt, menuColor) Then
                Dim favIndex As Integer = -1
                TryGetFavoriteIndexAtPoint(pt, favIndex)
                ShowColorContextMenu(e.Location, menuColor, favIndex)
            End If
            Return
        End If

        If e.Button = MouseButtons.Right Then
            ' The large colour boxes retain their context menu.
            If primaryRect.Contains(pt) Then
                ShowColorContextMenu(e.Location, PrimaryColor, -1)
                Return
            End If
            If secondaryRect.Contains(pt) Then
                ShowColorContextMenu(e.Location, SecondaryColor, -1)
                Return
            End If

            ' Palette cells and favorite swatches use right-click for the secondary colour.
            ResetLastCell()
            ApplyPaletteColorAtPoint(pt, False)
            Return
        End If

        If e.Button <> MouseButtons.Left Then Return

        If primaryRect.Contains(pt) Then
            PrimaryColor = PickCustomColor(PrimaryColor)
            SyncActiveTextColors()
            GB_Color.Invalidate()
            Return
        End If

        If secondaryRect.Contains(pt) Then
            SecondaryColor = PickCustomColor(SecondaryColor)
            SyncActiveTextColors()
            GB_Color.Invalidate()
            Return
        End If

        ResetLastCell()
        ApplyPaletteColorAtPoint(pt, True)
    End Sub

    Private Sub GB_Color_MouseMove(sender As Object, e As MouseEventArgs) Handles GB_Color.MouseMove
        If e.Button = MouseButtons.Left Then
            ApplyPaletteColorAtPoint(ColorBoxDesignPoint(e.Location), True)
        ElseIf e.Button = MouseButtons.Right Then
            ApplyPaletteColorAtPoint(ColorBoxDesignPoint(e.Location), False)
        End If
    End Sub

    Private Sub GB_Color_MouseUp(sender As Object, e As MouseEventArgs) Handles GB_Color.MouseUp
        ResetLastCell()
    End Sub

    Private Sub ResetLastCell()
        lastGridCol = -1
        lastGridRow = -1
        lastGrayCol = -1
    End Sub

    Private Sub ApplyPaletteColorAtPoint(pt As Point, setPrimary As Boolean)
        Dim picked As Color
        If Not TryGetColorAtPoint(pt, picked) Then Return

        If setPrimary Then
            If PrimaryColor.Equals(picked) Then Return
            PrimaryColor = picked
        Else
            If SecondaryColor.Equals(picked) Then Return
            SecondaryColor = picked
        End If
        SyncActiveTextColors()

        ' Repaint the whole panel: a partial rect rounded to integer pixels leaves
        ' a sliver of the old colour (an outline) at high DPI scales.
        GB_Color.Invalidate()
    End Sub

    Private Function TryGetColorAtPoint(pt As Point, ByRef resultColor As Color) As Boolean
        Dim gridRect As New Rectangle(GridStartX, GridStartY, GridCols * CellSize, GridRows * CellSize)
        If gridRect.Contains(pt) Then
            Dim col As Integer = (pt.X - GridStartX) \ CellSize
            Dim row As Integer = (pt.Y - GridStartY) \ CellSize
            If col >= 0 AndAlso col < GridCols AndAlso row >= 0 AndAlso row < GridRows Then
                resultColor = GetGridColor(col, row)
                Return True
            End If
        End If

        Dim grayY As Integer = GridStartY + (GridRows * CellSize) + GrayOffsetY
        Dim grayRect As New Rectangle(GridStartX, grayY, GridCols * CellSize, CellSize)
        If grayRect.Contains(pt) Then
            Dim col As Integer = (pt.X - GridStartX) \ CellSize
            If col >= 0 AndAlso col < GridCols Then
                resultColor = GetGrayColor(col)
                Return True
            End If
        End If

        Dim favIndex As Integer = -1
        If TryGetFavoriteIndexAtPoint(pt, favIndex) Then
            resultColor = favoriteColors(favIndex)
            Return True
        End If

        Return False
    End Function

    Private Function FavoritesRowY() As Integer
        Return GridStartY + (GridRows * CellSize) + GrayOffsetY + CellSize + FavoritesOffsetY
    End Function

    Private Function TryGetFavoriteIndexAtPoint(pt As Point, ByRef index As Integer) As Boolean
        Dim favRect As New Rectangle(GridStartX, FavoritesRowY(), MaxFavorites * CellSize, CellSize)
        If Not favRect.Contains(pt) Then Return False

        Dim i As Integer = (pt.X - GridStartX) \ CellSize
        If i < 0 OrElse i >= favoriteColors.Count Then Return False
        index = i
        Return True
    End Function

    Private Sub EnsureColorContextMenu()
        If colorContextMenu IsNot Nothing Then Return

        colorContextMenu = New ContextMenuStrip()
        mnuCopyHex = New ToolStripMenuItem("Copy HEX")
        mnuAddFavorite = New ToolStripMenuItem("Add to Favorites")
        mnuRemoveFavorite = New ToolStripMenuItem("Remove from Favorites")

        AddHandler mnuCopyHex.Click, AddressOf ColorContextCopyHex_Click
        AddHandler mnuAddFavorite.Click, AddressOf ColorContextAddFavorite_Click
        AddHandler mnuRemoveFavorite.Click, AddressOf ColorContextRemoveFavorite_Click

        colorContextMenu.Items.AddRange(New ToolStripItem() {mnuCopyHex, mnuAddFavorite, mnuRemoveFavorite})
    End Sub

    Private Sub ShowColorContextMenu(clientPt As Point, ctxColor As Color, favIndex As Integer)
        EnsureColorContextMenu()
        contextColor = ctxColor
        contextFavoriteIndex = favIndex

        mnuCopyHex.Visible = True
        mnuAddFavorite.Visible = favIndex < 0 AndAlso
            favoriteColors.Count < MaxFavorites AndAlso Not FavoriteExists(ctxColor)
        mnuRemoveFavorite.Visible = favIndex >= 0

        colorContextMenu.Show(GB_Color, clientPt)
    End Sub

    Private Sub ColorContextCopyHex_Click(sender As Object, e As EventArgs)
        ' Plain RGB hex, not ARGB.
        Dim c As Color = contextColor
        Clipboard.SetText(String.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B))
    End Sub

    Private Sub ColorContextAddFavorite_Click(sender As Object, e As EventArgs)
        If contextColor.IsEmpty OrElse FavoriteExists(contextColor) Then Return
        If favoriteColors.Count >= MaxFavorites Then Return

        favoriteColors.Add(Color.FromArgb(contextColor.R, contextColor.G, contextColor.B))
        GB_Color.Invalidate()
    End Sub

    Private Sub ColorContextRemoveFavorite_Click(sender As Object, e As EventArgs)
        If contextFavoriteIndex < 0 OrElse contextFavoriteIndex >= favoriteColors.Count Then Return
        favoriteColors.RemoveAt(contextFavoriteIndex)
        GB_Color.Invalidate()
    End Sub

    Private Function FavoriteExists(c As Color) As Boolean
        For Each fav As Color In favoriteColors
            If fav.R = c.R AndAlso fav.G = c.G AndAlso fav.B = c.B Then Return True
        Next
        Return False
    End Function

    Private Function PickCustomColor(currentColor As Color) As Color
        Using dialog As New ColorDialog()
            dialog.Color = currentColor
            dialog.FullOpen = True
            If dialog.ShowDialog() = DialogResult.OK Then
                Return dialog.Color
            End If
        End Using

        Return currentColor
    End Function

    Private Function GetGridColor(col As Integer, row As Integer) As Color
        If row = 0 Then
            Return baseColors(col)
        End If

        Dim baseColor As Color = baseColors(col)
        Dim darkColor As Color = Color.FromArgb(
        CInt(baseColor.R * 0.25),
        CInt(baseColor.G * 0.25),
        CInt(baseColor.B * 0.25)
    )
        Dim lightColor As Color = Color.FromArgb(
        baseColor.R + CInt((255 - baseColor.R) * 0.65),
        baseColor.G + CInt((255 - baseColor.G) * 0.65),
        baseColor.B + CInt((255 - baseColor.B) * 0.65)
    )

        Dim t As Single = CSng(row - 1) / CSng(GridRows - 2)
        Return InterpolateColor(darkColor, lightColor, t)
    End Function

    Private Function GetGrayColor(index As Integer) As Color
        Dim shade As Integer = CInt((255.0 * index) / (GridCols - 1))
        Return Color.FromArgb(shade, shade, shade)
    End Function

    Private Function InterpolateColor(startColor As Color, endColor As Color, amount As Single) As Color
        Dim r As Integer = CInt(startColor.R + ((endColor.R - startColor.R) * amount))
        Dim gr As Integer = CInt(startColor.G + ((endColor.G - startColor.G) * amount))
        Dim b As Integer = CInt(startColor.B + ((endColor.B - startColor.B) * amount))
        Return Color.FromArgb(r, gr, b)
    End Function
#End Region

    Private Sub NumSize_ValueChanged(sender As Object, e As EventArgs) Handles NumSize.ValueChanged
        BrushSize = NumSize.Value
        If sizeSlider IsNot Nothing AndAlso sizeSlider.Value <> CInt(NumSize.Value) Then
            sizeSlider.Value = CInt(NumSize.Value)
        End If
    End Sub

    Private Sub NumTolerance_ValueChanged(sender As Object, e As EventArgs) Handles NumTolerance.ValueChanged
        WandTolerance = CInt(NumTolerance.Value)
        If toleranceSlider IsNot Nothing AndAlso toleranceSlider.Value <> CInt(NumTolerance.Value) Then
            toleranceSlider.Value = CInt(NumTolerance.Value)
        End If
    End Sub

    Private Sub Chk_Tolerance_CheckedChanged(sender As Object, e As EventArgs) Handles Chk_Tolerance.CheckedChanged
        WandColorOnly = Chk_Tolerance.Checked
    End Sub

    Private Sub SBTN1_Click(sender As Object, e As EventArgs) Handles SBTN1.Click
        NumSize.Value = 1
    End Sub

    Private Sub SBTN2_Click(sender As Object, e As EventArgs) Handles SBTN2.Click
        NumSize.Value = 2
    End Sub

    Private Sub SBTN3_Click(sender As Object, e As EventArgs) Handles SBTN3.Click
        NumSize.Value = 5
    End Sub

    Private Sub SBTN4_Click(sender As Object, e As EventArgs) Handles SBTN4.Click
        NumSize.Value = 7
    End Sub

    Private Sub SBTN5_Click(sender As Object, e As EventArgs) Handles SBTN5.Click
        NumSize.Value = 12
    End Sub

    Private Sub SBTN6_Click(sender As Object, e As EventArgs) Handles SBTN6.Click
        NumSize.Value = 20
    End Sub

    Private Sub RB_CM_CheckedChanged(sender As Object, e As EventArgs) Handles RB_CM2.CheckedChanged, RB_CM1.CheckedChanged
        If RB_CM1.Checked = True Then
            IsReplaceMode = False
        ElseIf RB_CM2.Checked = True Then
            IsReplaceMode = True
        End If
    End Sub

    Private Sub NumOpacity1_ValueChanged(sender As Object, e As EventArgs) Handles NumOpacity1.ValueChanged, NumOpacity2.ValueChanged
        If Chk_OpacitySync IsNot Nothing AndAlso Chk_OpacitySync.Checked AndAlso sender Is NumOpacity1 Then
            If NumOpacity2.Value <> NumOpacity1.Value Then NumOpacity2.Value = NumOpacity1.Value
        End If
        If opacitySlider1 IsNot Nothing AndAlso opacitySlider1.Value <> CInt(NumOpacity1.Value) Then
            opacitySlider1.Value = CInt(NumOpacity1.Value)
        End If
        If opacitySlider2 IsNot Nothing AndAlso opacitySlider2.Value <> CInt(NumOpacity2.Value) Then
            opacitySlider2.Value = CInt(NumOpacity2.Value)
        End If
        ' The preview boxes show the opacity-blended colours, so refresh those only.
        If GB_Color IsNot Nothing Then GB_Color.Invalidate()
        ' Opacity only affects future strokes - never repaint the canvas here.
    End Sub

    Private Sub Chk_OpacitySync_CheckedChanged(sender As Object, e As EventArgs) Handles Chk_OpacitySync.CheckedChanged
        NumOpacity2.Enabled = Not Chk_OpacitySync.Checked
        If opacitySlider2 IsNot Nothing Then opacitySlider2.Enabled = Not Chk_OpacitySync.Checked
        If Chk_OpacitySync.Checked AndAlso NumOpacity2.Value <> NumOpacity1.Value Then
            NumOpacity2.Value = NumOpacity1.Value
        End If
    End Sub

    Private Sub SaveToolStripButton_Click(sender As Object, e As EventArgs) Handles SaveToolStripButton.Click
        SaveImageFile(True)
    End Sub

    Private Sub TBTN1_Click(sender As Object, e As EventArgs) Handles TBTN1.Click
        SetSelectTool(ToolType.Pencil)
    End Sub

    Private Sub TBTN2_Click(sender As Object, e As EventArgs) Handles TBTN2.Click
        SetSelectTool(ToolType.GradientBrush)
    End Sub

    Private Sub TBTN3_Click(sender As Object, e As EventArgs) Handles TBTN3.Click
        SetSelectTool(ToolType.Eraser)
    End Sub

    Private Sub TBTN4_Click(sender As Object, e As EventArgs) Handles TBTN4.Click
        SetSelectTool(ToolType.ColorPicker)
    End Sub

    Private Sub TBTN5_Click(sender As Object, e As EventArgs) Handles TBTN5.Click
        SetSelectTool(ToolType.Line)
    End Sub

    Private Sub TBTN6_Click(sender As Object, e As EventArgs) Handles TBTN6.Click
        SetSelectTool(ToolType.Triangle)
    End Sub

    Private Sub TBTN7_Click(sender As Object, e As EventArgs) Handles TBTN7.Click
        SetSelectTool(ToolType.Rectangle)
    End Sub

    Private Sub TBTN8_Click(sender As Object, e As EventArgs) Handles TBTN8.Click
        SetSelectTool(ToolType.Ellipse)
    End Sub

    Private Sub TBTN9_Click(sender As Object, e As EventArgs) Handles TBTN9.Click
        SetSelectTool(ToolType.Curve)
    End Sub

    Private Sub TBTN10_Click(sender As Object, e As EventArgs) Handles TBTN10.Click
        SetSelectTool(ToolType.SelectRect)
    End Sub

    Private Sub TBTN11_Click(sender As Object, e As EventArgs) Handles TBTN11.Click
        SetSelectTool(ToolType.Fill)
    End Sub

    Private Sub TBTN12_Click(sender As Object, e As EventArgs) Handles TBTN12.Click
        SetSelectTool(ToolType.ReplaceColor)
    End Sub

    Private Sub TBTN13_Click(sender As Object, e As EventArgs) Handles TBTN13.Click
        SetSelectTool(ToolType.Text)
    End Sub

    Private Sub TBTN14_Click(sender As Object, e As EventArgs) Handles TBTN14.Click
        SetSelectTool(ToolType.SelectMagicWand)
    End Sub

    Private Sub TBTN15_Click(sender As Object, e As EventArgs) Handles TBTN15.Click
        SetSelectTool(ToolType.SelectBrush)
    End Sub
End Class

Public Enum ToolType
    Pencil
    Eraser
    Fill
    ColorPicker
    ReplaceColor
    SprayPaint
    GradientBrush
    Line
    Rectangle
    Ellipse
    Triangle
    Hexagon
    Star
    Curve
    Text
    SelectRect
    SelectLasso
    SelectMagicWand
    SelectBrush
    GradientRay
End Enum

Public Enum ShapeFillMode
    OutlineOnly
    SolidPrimary
    FillSecondary
End Enum

Public Class ActiveTextObject
    Public RawText As String = String.Empty
    Public Position As Point
    Public TextFont As Font
    Public TextColor As Color = Color.Black
    Public BackColor As Color = Color.Transparent
    Public IsRightClick As Boolean = False

    Public Function GetFormattedText() As String
        If String.IsNullOrEmpty(RawText) Then Return String.Empty
        Return RawText.Replace("##", ChrW(1)).Replace("#", vbCrLf).Replace(ChrW(1), "#")
    End Function
End Class

Public Class TileChange
    Public Property Bounds As Rectangle
    Public Property BeforePixels As Byte()
    Public Property AfterPixels As Byte()
End Class

Public Class HistoryItem
    Implements IDisposable

    Public Property State As Bitmap              ' full snapshot; Nothing for tile deltas
    Public Property Changes As List(Of TileChange)
    Public Property ActionName As String
    Public Property Thumbnail As Bitmap
    Public Property ByteCost As Long

    Public Sub New(bmp As Bitmap, name As String)
        Me.State = DirectCast(bmp.Clone(), Bitmap)
        Me.ActionName = name
        Me.Thumbnail = CreateThumbnail(bmp)
        Me.ByteCost = CLng(bmp.Width) * CLng(bmp.Height) * 4L
    End Sub

    Public Sub New(changesList As List(Of TileChange), name As String, bmp As Bitmap)
        Me.Changes = changesList
        Me.ActionName = name
        Me.Thumbnail = CreateThumbnail(bmp)
        Dim cost As Long = 0
        For Each c As TileChange In changesList
            cost += CLng(c.BeforePixels.Length) + CLng(c.AfterPixels.Length)
        Next
        Me.ByteCost = cost
    End Sub

    Private Function CreateThumbnail(bmp As Bitmap) As Bitmap
        Dim thumb As New Bitmap(16, 16, PixelFormat.Format32bppArgb)
        Using g As Graphics = Graphics.FromImage(thumb)
            g.InterpolationMode = InterpolationMode.NearestNeighbor
            g.Clear(Color.Transparent)
            g.DrawImage(bmp, 0, 0, 16, 16)
        End Using
        Return thumb
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        If State IsNot Nothing Then State.Dispose()
        If Thumbnail IsNot Nothing Then Thumbnail.Dispose()
    End Sub
End Class

' A slim GameMaker-style bar: outline plus a single filled portion. Click anywhere
' to jump to that value, or drag to scrub like a TrackBar.
Public Class MiniSlider
    Inherits Control

    Private _minimum As Integer = 0
    Private _maximum As Integer = 255
    Private _value As Integer = 255
    Private dragging As Boolean = False

    Public Property Minimum As Integer
        Get
            Return _minimum
        End Get
        Set(v As Integer)
            _minimum = v
            If _minimum > _maximum Then _maximum = _minimum
            If _value < _minimum Then _value = _minimum
            Invalidate()
        End Set
    End Property

    Public Property Maximum As Integer
        Get
            Return _maximum
        End Get
        Set(v As Integer)
            _maximum = Math.Max(_minimum + 1, v)
            If _value > _maximum Then _value = _maximum
            Invalidate()
        End Set
    End Property

    Public Property Value As Integer
        Get
            Return _value
        End Get
        Set(v As Integer)
            Dim clamped As Integer = Math.Max(_minimum, Math.Min(_maximum, v))
            If clamped <> _value Then
                _value = clamped
                RaiseEvent ValueChanged(Me, EventArgs.Empty)
                Invalidate()
            End If
        End Set
    End Property

    Public Property FillColor As Color = Color.FromArgb(0, 120, 215)

    Public Event ValueChanged As EventHandler

    Public Sub New()
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.UserPaint Or ControlStyles.OptimizedDoubleBuffer, True)
        Width = 80
        Height = 12
        BackColor = SystemColors.Control
        ForeColor = SystemColors.ControlText
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        MyBase.OnPaint(e)
        Dim g As Graphics = e.Graphics
        g.Clear(BackColor)
        Dim outer As New Rectangle(0, 0, Width - 1, Height - 1)
        Using p As New Pen(ForeColor)
            g.DrawRectangle(p, outer)
        End Using

        Dim span As Integer = _maximum - _minimum
        If span <= 0 Then Return
        Dim usable As Integer = Math.Max(1, Width - 2)
        Dim fillW As Integer = CInt(Math.Round((_value - _minimum) / CDbl(span) * usable))
        fillW = Math.Max(0, Math.Min(usable, fillW))
        If fillW > 0 Then
            Using b As New SolidBrush(FillColor)
                g.FillRectangle(b, 1, 1, fillW, Height - 2)
            End Using
        End If
    End Sub

    Private Sub SetValueFromX(x As Integer)
        Dim usable As Integer = Math.Max(1, Width - 2)
        Dim frac As Double = Math.Max(0.0, Math.Min(1.0, (x - 1) / CDbl(usable)))
        Value = CInt(Math.Round(_minimum + frac * (_maximum - _minimum)))
    End Sub

    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        MyBase.OnMouseDown(e)
        If e.Button = MouseButtons.Left Then
            dragging = True
            SetValueFromX(e.X)
        End If
    End Sub

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        MyBase.OnMouseMove(e)
        If dragging Then SetValueFromX(e.X)
    End Sub

    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
        MyBase.OnMouseUp(e)
        dragging = False
    End Sub

    Public Sub ScrollBy(delta As Integer)
        If delta = 0 Then Return
        Dim stepSize As Integer = Math.Max(1, (_maximum - _minimum) \ 20)
        If delta > 0 Then
            Value = _value + stepSize
        Else
            Value = _value - stepSize
        End If
    End Sub

    Protected Overrides Sub OnMouseWheel(e As MouseEventArgs)
        MyBase.OnMouseWheel(e)
        ScrollBy(e.Delta)
    End Sub
End Class