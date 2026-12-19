<Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()> _
Partial Class PreviewForm
    Inherits System.Windows.Forms.Form

    'Form overrides dispose to clean up the component list.
    <System.Diagnostics.DebuggerNonUserCode()> _
    Protected Overrides Sub Dispose(ByVal disposing As Boolean)
        Try
            If disposing AndAlso components IsNot Nothing Then
                components.Dispose()
            End If
        Finally
            MyBase.Dispose(disposing)
        End Try
    End Sub

    'Required by the Windows Form Designer
    Private components As System.ComponentModel.IContainer

    'NOTE: The following procedure is required by the Windows Form Designer
    'It can be modified using the Windows Form Designer.  
    'Do not modify it using the code editor.
    <System.Diagnostics.DebuggerStepThrough()> _
    Private Sub InitializeComponent()
        Me.pnlMain = New System.Windows.Forms.Panel()
        Me.nudFPS = New System.Windows.Forms.NumericUpDown()
        Me.btnPlayAnimation = New System.Windows.Forms.Button()
        Me.Label3 = New System.Windows.Forms.Label()
        Me.btnDeleteFrame = New System.Windows.Forms.Button()
        Me.btnPreviousFrame = New System.Windows.Forms.Button()
        Me.btnNextFrame = New System.Windows.Forms.Button()
        Me.btnEditFrame = New System.Windows.Forms.Button()
        Me.Label2 = New System.Windows.Forms.Label()
        Me.btnEdit = New System.Windows.Forms.Button()
        Me.btnLoad = New System.Windows.Forms.Button()
        Me.txtName = New System.Windows.Forms.TextBox()
        Me.Label1 = New System.Windows.Forms.Label()
        Me.pbPreview = New System.Windows.Forms.PictureBox()
        Me.Panel1 = New System.Windows.Forms.Panel()
        Me.pnlMain.SuspendLayout()
        CType(Me.nudFPS, System.ComponentModel.ISupportInitialize).BeginInit()
        CType(Me.pbPreview, System.ComponentModel.ISupportInitialize).BeginInit()
        Me.Panel1.SuspendLayout()
        Me.SuspendLayout()
        '
        'pnlMain
        '
        Me.pnlMain.Controls.Add(Me.nudFPS)
        Me.pnlMain.Controls.Add(Me.btnPlayAnimation)
        Me.pnlMain.Controls.Add(Me.Label3)
        Me.pnlMain.Controls.Add(Me.btnDeleteFrame)
        Me.pnlMain.Controls.Add(Me.btnPreviousFrame)
        Me.pnlMain.Controls.Add(Me.btnNextFrame)
        Me.pnlMain.Controls.Add(Me.btnEditFrame)
        Me.pnlMain.Controls.Add(Me.Label2)
        Me.pnlMain.Controls.Add(Me.btnEdit)
        Me.pnlMain.Controls.Add(Me.btnLoad)
        Me.pnlMain.Controls.Add(Me.txtName)
        Me.pnlMain.Controls.Add(Me.Label1)
        Me.pnlMain.Dock = System.Windows.Forms.DockStyle.Left
        Me.pnlMain.Location = New System.Drawing.Point(0, 0)
        Me.pnlMain.Name = "pnlMain"
        Me.pnlMain.Size = New System.Drawing.Size(162, 371)
        Me.pnlMain.TabIndex = 0
        '
        'nudFPS
        '
        Me.nudFPS.Location = New System.Drawing.Point(47, 250)
        Me.nudFPS.Maximum = New Decimal(New Integer() {60, 0, 0, 0})
        Me.nudFPS.Minimum = New Decimal(New Integer() {1, 0, 0, 0})
        Me.nudFPS.Name = "nudFPS"
        Me.nudFPS.Size = New System.Drawing.Size(65, 22)
        Me.nudFPS.TabIndex = 11
        Me.nudFPS.Value = New Decimal(New Integer() {1, 0, 0, 0})
        '
        'btnPlayAnimation
        '
        Me.btnPlayAnimation.Location = New System.Drawing.Point(118, 248)
        Me.btnPlayAnimation.Name = "btnPlayAnimation"
        Me.btnPlayAnimation.Size = New System.Drawing.Size(24, 24)
        Me.btnPlayAnimation.TabIndex = 10
        Me.btnPlayAnimation.UseVisualStyleBackColor = True
        '
        'Label3
        '
        Me.Label3.Anchor = CType(((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Left) _
            Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.Label3.AutoEllipsis = True
        Me.Label3.Location = New System.Drawing.Point(12, 228)
        Me.Label3.Name = "Label3"
        Me.Label3.Size = New System.Drawing.Size(130, 49)
        Me.Label3.TabIndex = 9
        Me.Label3.Text = "Mini player:" & Global.Microsoft.VisualBasic.ChrW(13) & Global.Microsoft.VisualBasic.ChrW(10) & Global.Microsoft.VisualBasic.ChrW(13) & Global.Microsoft.VisualBasic.ChrW(10) & "FPS:"
        '
        'btnDeleteFrame
        '
        Me.btnDeleteFrame.Location = New System.Drawing.Point(15, 192)
        Me.btnDeleteFrame.Name = "btnDeleteFrame"
        Me.btnDeleteFrame.Size = New System.Drawing.Size(24, 24)
        Me.btnDeleteFrame.TabIndex = 8
        Me.btnDeleteFrame.Text = "delete"
        Me.btnDeleteFrame.UseVisualStyleBackColor = True
        '
        'btnPreviousFrame
        '
        Me.btnPreviousFrame.Location = New System.Drawing.Point(88, 192)
        Me.btnPreviousFrame.Name = "btnPreviousFrame"
        Me.btnPreviousFrame.Size = New System.Drawing.Size(24, 24)
        Me.btnPreviousFrame.TabIndex = 7
        Me.btnPreviousFrame.UseVisualStyleBackColor = True
        '
        'btnNextFrame
        '
        Me.btnNextFrame.Location = New System.Drawing.Point(118, 192)
        Me.btnNextFrame.Name = "btnNextFrame"
        Me.btnNextFrame.Size = New System.Drawing.Size(24, 24)
        Me.btnNextFrame.TabIndex = 6
        Me.btnNextFrame.UseVisualStyleBackColor = True
        '
        'btnEditFrame
        '
        Me.btnEditFrame.Location = New System.Drawing.Point(15, 157)
        Me.btnEditFrame.Name = "btnEditFrame"
        Me.btnEditFrame.Size = New System.Drawing.Size(127, 29)
        Me.btnEditFrame.TabIndex = 5
        Me.btnEditFrame.Text = "Edit Current frame"
        Me.btnEditFrame.UseVisualStyleBackColor = True
        '
        'Label2
        '
        Me.Label2.Anchor = CType((((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Bottom) _
            Or System.Windows.Forms.AnchorStyles.Left) _
            Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.Label2.AutoEllipsis = True
        Me.Label2.Location = New System.Drawing.Point(12, 297)
        Me.Label2.Name = "Label2"
        Me.Label2.Size = New System.Drawing.Size(130, 65)
        Me.Label2.TabIndex = 4
        Me.Label2.Text = "Info:"
        '
        'btnEdit
        '
        Me.btnEdit.Location = New System.Drawing.Point(15, 102)
        Me.btnEdit.Name = "btnEdit"
        Me.btnEdit.Size = New System.Drawing.Size(127, 29)
        Me.btnEdit.TabIndex = 3
        Me.btnEdit.Text = "Edit Image"
        Me.btnEdit.UseVisualStyleBackColor = True
        '
        'btnLoad
        '
        Me.btnLoad.Location = New System.Drawing.Point(15, 67)
        Me.btnLoad.Name = "btnLoad"
        Me.btnLoad.Size = New System.Drawing.Size(127, 29)
        Me.btnLoad.TabIndex = 2
        Me.btnLoad.Text = "Load Image"
        Me.btnLoad.UseVisualStyleBackColor = True
        '
        'txtName
        '
        Me.txtName.Location = New System.Drawing.Point(15, 25)
        Me.txtName.Name = "txtName"
        Me.txtName.Size = New System.Drawing.Size(127, 22)
        Me.txtName.TabIndex = 1
        '
        'Label1
        '
        Me.Label1.AutoSize = True
        Me.Label1.Location = New System.Drawing.Point(12, 9)
        Me.Label1.Name = "Label1"
        Me.Label1.Size = New System.Drawing.Size(39, 13)
        Me.Label1.TabIndex = 0
        Me.Label1.Text = "Name:"
        '
        'pbPreview
        '
        Me.pbPreview.Location = New System.Drawing.Point(0, 0)
        Me.pbPreview.Name = "pbPreview"
        Me.pbPreview.Size = New System.Drawing.Size(495, 371)
        Me.pbPreview.SizeMode = System.Windows.Forms.PictureBoxSizeMode.AutoSize
        Me.pbPreview.TabIndex = 1
        Me.pbPreview.TabStop = False
        '
        'Panel1
        '
        Me.Panel1.AutoScroll = True
        Me.Panel1.Controls.Add(Me.pbPreview)
        Me.Panel1.Dock = System.Windows.Forms.DockStyle.Fill
        Me.Panel1.Location = New System.Drawing.Point(162, 0)
        Me.Panel1.Name = "Panel1"
        Me.Panel1.Size = New System.Drawing.Size(495, 371)
        Me.Panel1.TabIndex = 2
        '
        'PreviewForm
        '
        Me.AutoScaleDimensions = New System.Drawing.SizeF(6.0!, 13.0!)
        Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font
        Me.ClientSize = New System.Drawing.Size(657, 371)
        Me.Controls.Add(Me.Panel1)
        Me.Controls.Add(Me.pnlMain)
        Me.Name = "PreviewForm"
        Me.Text = "PreviewForm"
        Me.pnlMain.ResumeLayout(False)
        Me.pnlMain.PerformLayout()
        CType(Me.nudFPS, System.ComponentModel.ISupportInitialize).EndInit()
        CType(Me.pbPreview, System.ComponentModel.ISupportInitialize).EndInit()
        Me.Panel1.ResumeLayout(False)
        Me.Panel1.PerformLayout()
        Me.ResumeLayout(False)

    End Sub

    Friend WithEvents pnlMain As Panel
    Friend WithEvents Label2 As Label
    Friend WithEvents btnEdit As Button
    Friend WithEvents btnLoad As Button
    Friend WithEvents txtName As TextBox
    Friend WithEvents Label1 As Label
    Friend WithEvents btnDeleteFrame As Button
    Friend WithEvents btnPreviousFrame As Button
    Friend WithEvents btnNextFrame As Button
    Friend WithEvents btnEditFrame As Button
    Friend WithEvents btnPlayAnimation As Button
    Friend WithEvents Label3 As Label
    Friend WithEvents pbPreview As PictureBox
    Friend WithEvents nudFPS As NumericUpDown
    Friend WithEvents Panel1 As Panel
End Class
