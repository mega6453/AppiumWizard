namespace Appium_Wizard
{
    partial class ScreenControl
    {
        /// <summary>
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(ScreenControl));
            ScreenWebView = new Microsoft.Web.WebView2.WinForms.WebView2();
            toolStrip1 = new ToolStrip();
            AlwaysOnTopToolStripButton = new ToolStripButton();
            toolStripSplitButton1 = new ToolStripSeparator();
            navigationHomeSplitButton = new ToolStripSplitButton();
            recentToolStripMenuItem = new ToolStripMenuItem();
            backToolStripMenuItem = new ToolStripMenuItem();
            launchSettingsToolStripMenuItem = new ToolStripMenuItem();
            controlCenterToolStripMenuItem = new ToolStripMenuItem();
            MoreToolStripButton = new ToolStripDropDownButton();
            UnlockScreen = new ToolStripMenuItem();
            manageAppsToolStripMenuItem = new ToolStripMenuItem();
            viewDeviceLogsToolStripMenuItem = new ToolStripMenuItem();
            deviceInfoToolStripMenuItem = new ToolStripMenuItem();
            showDeviceInfoToolStripMenuItem = new ToolStripMenuItem();
            copySerialNumberToolStripMenuItem = new ToolStripMenuItem();
            copyUDIDToolStripMenuItem = new ToolStripMenuItem();
            copyModelNumberToolStripMenuItem = new ToolStripMenuItem();
            copyOSVersionToolStripMenuItem = new ToolStripMenuItem();
            copyAllInfoToolStripMenuItem = new ToolStripMenuItem();
            infoToolStripMenuItem = new ToolStripMenuItem();
            copyProxyPortToolStripMenuItem1 = new ToolStripMenuItem();
            copyScreenPortToolStripMenuItem1 = new ToolStripMenuItem();
            copySessionIDToolStripMenuItem1 = new ToolStripMenuItem();
            copySessionURLToolStripMenuItem1 = new ToolStripMenuItem();
            executionStatusSettingsToolStripMenuItem = new ToolStripMenuItem();
            showStatusTextToolStripMenuItem = new ToolStripMenuItem();
            showDrawingToolStripMenuItem = new ToolStripMenuItem();
            RecordAndStopRecordingSteps = new ToolStripSplitButton();
            playStepsToolStripMenuItem = new ToolStripMenuItem();
            playStepsWithRepetitionsToolStripMenuItem = new ToolStripMenuItem();
            playStepsWithDurationToolStripMenuItem = new ToolStripMenuItem();
            readMeToolStripMenuItem = new ToolStripMenuItem();
            TakeScreenshotToolStripSplitButton1 = new ToolStripSplitButton();
            recordScreenToolStripMenuItem = new ToolStripMenuItem();
            toolStripButton1 = new ToolStripSeparator();
            objectSpyButton = new ToolStripSplitButton();
            appiumInspectorToolStripMenuItem = new ToolStripMenuItem();
            statusStrip1 = new StatusStrip();
            toolStripStatusLabel = new ToolStripStatusLabel();
            ((System.ComponentModel.ISupportInitialize)ScreenWebView).BeginInit();
            toolStrip1.SuspendLayout();
            statusStrip1.SuspendLayout();
            SuspendLayout();
            // 
            // ScreenWebView
            // 
            ScreenWebView.AllowExternalDrop = true;
            ScreenWebView.CreationProperties = null;
            ScreenWebView.DefaultBackgroundColor = Color.White;
            ScreenWebView.Dock = DockStyle.Fill;
            ScreenWebView.Location = new Point(0, 0);
            ScreenWebView.Margin = new Padding(2);
            ScreenWebView.Name = "ScreenWebView";
            ScreenWebView.Size = new Size(452, 346);
            ScreenWebView.TabIndex = 0;
            ScreenWebView.ZoomFactor = 1D;
            ScreenWebView.KeyDown += ScreenWebView_KeyDown;
            ScreenWebView.KeyPress += SendKeys;
            ScreenWebView.MouseDown += WebView_MouseDown;
            ScreenWebView.MouseMove += GetMouseCoordinate;
            ScreenWebView.MouseUp += WebView_MouseUp;
            ScreenWebView.PreviewKeyDown += ScreenWebView_PreviewKeyDown;
            // 
            // toolStrip1
            // 
            toolStrip1.BackColor = SystemColors.ControlLightLight;
            toolStrip1.Dock = DockStyle.Bottom;
            toolStrip1.ImageScalingSize = new Size(24, 24);
            toolStrip1.Items.AddRange(new ToolStripItem[] { AlwaysOnTopToolStripButton, toolStripSplitButton1, navigationHomeSplitButton, MoreToolStripButton, RecordAndStopRecordingSteps, TakeScreenshotToolStripSplitButton1, toolStripButton1, objectSpyButton });
            toolStrip1.LayoutStyle = ToolStripLayoutStyle.HorizontalStackWithOverflow;
            toolStrip1.Location = new Point(0, 346);
            toolStrip1.Name = "toolStrip1";
            toolStrip1.RenderMode = ToolStripRenderMode.System;
            toolStrip1.Size = new Size(452, 31);
            toolStrip1.TabIndex = 1;
            toolStrip1.Text = "toolStrip1";
            // 
            // AlwaysOnTopToolStripButton
            // 
            AlwaysOnTopToolStripButton.Alignment = ToolStripItemAlignment.Right;
            AlwaysOnTopToolStripButton.DisplayStyle = ToolStripItemDisplayStyle.Image;
            AlwaysOnTopToolStripButton.Image = Appium_Wizard.Properties.Resources.pin;
            AlwaysOnTopToolStripButton.ImageTransparentColor = Color.Magenta;
            AlwaysOnTopToolStripButton.Name = "AlwaysOnTopToolStripButton";
            AlwaysOnTopToolStripButton.Size = new Size(28, 28);
            AlwaysOnTopToolStripButton.ToolTipText = "Always on Top";
            AlwaysOnTopToolStripButton.Click += AlwaysOnTop_Click;
            // 
            // toolStripSplitButton1
            // 
            toolStripSplitButton1.Alignment = ToolStripItemAlignment.Right;
            toolStripSplitButton1.Name = "toolStripSplitButton1";
            toolStripSplitButton1.Size = new Size(6, 31);
            // 
            // navigationHomeSplitButton
            // 
            navigationHomeSplitButton.Alignment = ToolStripItemAlignment.Right;
            navigationHomeSplitButton.DisplayStyle = ToolStripItemDisplayStyle.Image;
            navigationHomeSplitButton.DropDownItems.AddRange(new ToolStripItem[] { recentToolStripMenuItem, backToolStripMenuItem, launchSettingsToolStripMenuItem, controlCenterToolStripMenuItem });
            navigationHomeSplitButton.Image = Appium_Wizard.Properties.Resources.home;
            navigationHomeSplitButton.ImageTransparentColor = Color.Magenta;
            navigationHomeSplitButton.Name = "navigationHomeSplitButton";
            navigationHomeSplitButton.Size = new Size(40, 28);
            navigationHomeSplitButton.Text = "toolStripSplitButton1";
            navigationHomeSplitButton.ToolTipText = "Home";
            navigationHomeSplitButton.ButtonClick += navigationHomeSplitButton_ButtonClick;
            // 
            // recentToolStripMenuItem
            // 
            recentToolStripMenuItem.Image = Appium_Wizard.Properties.Resources.recentApps;
            recentToolStripMenuItem.Name = "recentToolStripMenuItem";
            recentToolStripMenuItem.Size = new Size(158, 22);
            recentToolStripMenuItem.Text = "Recent";
            recentToolStripMenuItem.Click += recentToolStripMenuItem_Click;
            // 
            // backToolStripMenuItem
            // 
            backToolStripMenuItem.Image = Appium_Wizard.Properties.Resources.left_arrow;
            backToolStripMenuItem.Name = "backToolStripMenuItem";
            backToolStripMenuItem.Size = new Size(158, 22);
            backToolStripMenuItem.Text = "Back";
            backToolStripMenuItem.Click += backToolStripMenuItem_Click;
            // 
            // launchSettingsToolStripMenuItem
            // 
            launchSettingsToolStripMenuItem.Image = Appium_Wizard.Properties.Resources.settings;
            launchSettingsToolStripMenuItem.Name = "launchSettingsToolStripMenuItem";
            launchSettingsToolStripMenuItem.Size = new Size(158, 22);
            launchSettingsToolStripMenuItem.Text = "Launch Settings";
            launchSettingsToolStripMenuItem.Click += launchSettingsToolStripMenuItem_Click;
            // 
            // controlCenterToolStripMenuItem
            // 
            controlCenterToolStripMenuItem.Image = Appium_Wizard.Properties.Resources.toggle_button;
            controlCenterToolStripMenuItem.Name = "controlCenterToolStripMenuItem";
            controlCenterToolStripMenuItem.Size = new Size(158, 22);
            controlCenterToolStripMenuItem.Text = "Control center";
            controlCenterToolStripMenuItem.Click += controlCenterToolStripMenuItem_Click;
            // 
            // MoreToolStripButton
            // 
            MoreToolStripButton.DisplayStyle = ToolStripItemDisplayStyle.Image;
            MoreToolStripButton.DropDownItems.AddRange(new ToolStripItem[] { UnlockScreen, manageAppsToolStripMenuItem, viewDeviceLogsToolStripMenuItem, deviceInfoToolStripMenuItem, infoToolStripMenuItem, executionStatusSettingsToolStripMenuItem });
            MoreToolStripButton.Image = Appium_Wizard.Properties.Resources.ellipsis;
            MoreToolStripButton.ImageTransparentColor = Color.Magenta;
            MoreToolStripButton.Name = "MoreToolStripButton";
            MoreToolStripButton.Size = new Size(37, 28);
            MoreToolStripButton.ToolTipText = "More...";
            // 
            // UnlockScreen
            // 
            UnlockScreen.Image = Appium_Wizard.Properties.Resources.Unlock;
            UnlockScreen.Name = "UnlockScreen";
            UnlockScreen.Size = new Size(205, 22);
            UnlockScreen.Text = "Unlock Screen";
            UnlockScreen.Click += UnlockScreen_Click;
            // 
            // manageAppsToolStripMenuItem
            // 
            manageAppsToolStripMenuItem.Image = Appium_Wizard.Properties.Resources.application;
            manageAppsToolStripMenuItem.Name = "manageAppsToolStripMenuItem";
            manageAppsToolStripMenuItem.Size = new Size(205, 22);
            manageAppsToolStripMenuItem.Text = "Manage Apps";
            manageAppsToolStripMenuItem.Click += manageAppsToolStripMenuItem_Click;
            // 
            // viewDeviceLogsToolStripMenuItem
            // 
            viewDeviceLogsToolStripMenuItem.Image = Appium_Wizard.Properties.Resources.log;
            viewDeviceLogsToolStripMenuItem.Name = "viewDeviceLogsToolStripMenuItem";
            viewDeviceLogsToolStripMenuItem.Size = new Size(205, 22);
            viewDeviceLogsToolStripMenuItem.Text = "View Device Logs";
            viewDeviceLogsToolStripMenuItem.Click += viewDeviceLogsToolStripMenuItem_Click;
            // 
            // deviceInfoToolStripMenuItem
            // 
            deviceInfoToolStripMenuItem.DropDownItems.AddRange(new ToolStripItem[] { showDeviceInfoToolStripMenuItem, copySerialNumberToolStripMenuItem, copyUDIDToolStripMenuItem, copyModelNumberToolStripMenuItem, copyOSVersionToolStripMenuItem, copyAllInfoToolStripMenuItem });
            deviceInfoToolStripMenuItem.Image = Appium_Wizard.Properties.Resources.information;
            deviceInfoToolStripMenuItem.Name = "deviceInfoToolStripMenuItem";
            deviceInfoToolStripMenuItem.Size = new Size(205, 22);
            deviceInfoToolStripMenuItem.Text = "Device Info";
            // 
            // showDeviceInfoToolStripMenuItem
            // 
            showDeviceInfoToolStripMenuItem.Image = Appium_Wizard.Properties.Resources.Discussion;
            showDeviceInfoToolStripMenuItem.Name = "showDeviceInfoToolStripMenuItem";
            showDeviceInfoToolStripMenuItem.Size = new Size(186, 22);
            showDeviceInfoToolStripMenuItem.Text = "Show Device Info";
            showDeviceInfoToolStripMenuItem.Click += showDeviceInfoToolStripMenuItem_Click;
            // 
            // copySerialNumberToolStripMenuItem
            // 
            copySerialNumberToolStripMenuItem.Image = Appium_Wizard.Properties.Resources.files;
            copySerialNumberToolStripMenuItem.Name = "copySerialNumberToolStripMenuItem";
            copySerialNumberToolStripMenuItem.Size = new Size(186, 22);
            copySerialNumberToolStripMenuItem.Text = "Copy Serial Number";
            copySerialNumberToolStripMenuItem.Click += copySerialNumberToolStripMenuItem_Click;
            // 
            // copyUDIDToolStripMenuItem
            // 
            copyUDIDToolStripMenuItem.Image = Appium_Wizard.Properties.Resources.files;
            copyUDIDToolStripMenuItem.Name = "copyUDIDToolStripMenuItem";
            copyUDIDToolStripMenuItem.Size = new Size(186, 22);
            copyUDIDToolStripMenuItem.Text = "Copy UDID";
            copyUDIDToolStripMenuItem.Click += copyUDIDToolStripMenuItem_Click;
            // 
            // copyModelNumberToolStripMenuItem
            // 
            copyModelNumberToolStripMenuItem.Image = Appium_Wizard.Properties.Resources.files;
            copyModelNumberToolStripMenuItem.Name = "copyModelNumberToolStripMenuItem";
            copyModelNumberToolStripMenuItem.Size = new Size(186, 22);
            copyModelNumberToolStripMenuItem.Text = "Copy Model Number";
            copyModelNumberToolStripMenuItem.Click += copyModelNumberToolStripMenuItem_Click;
            // 
            // copyOSVersionToolStripMenuItem
            // 
            copyOSVersionToolStripMenuItem.Image = Appium_Wizard.Properties.Resources.files;
            copyOSVersionToolStripMenuItem.Name = "copyOSVersionToolStripMenuItem";
            copyOSVersionToolStripMenuItem.Size = new Size(186, 22);
            copyOSVersionToolStripMenuItem.Text = "Copy OS Version";
            copyOSVersionToolStripMenuItem.Click += copyOSVersionToolStripMenuItem_Click;
            // 
            // copyAllInfoToolStripMenuItem
            // 
            copyAllInfoToolStripMenuItem.Image = Appium_Wizard.Properties.Resources.files;
            copyAllInfoToolStripMenuItem.Name = "copyAllInfoToolStripMenuItem";
            copyAllInfoToolStripMenuItem.Size = new Size(186, 22);
            copyAllInfoToolStripMenuItem.Text = "Copy All Info";
            copyAllInfoToolStripMenuItem.Click += copyAllInfoToolStripMenuItem_Click;
            // 
            // infoToolStripMenuItem
            // 
            infoToolStripMenuItem.DropDownItems.AddRange(new ToolStripItem[] { copyProxyPortToolStripMenuItem1, copyScreenPortToolStripMenuItem1, copySessionIDToolStripMenuItem1, copySessionURLToolStripMenuItem1 });
            infoToolStripMenuItem.Image = Appium_Wizard.Properties.Resources.information;
            infoToolStripMenuItem.Name = "infoToolStripMenuItem";
            infoToolStripMenuItem.Size = new Size(205, 22);
            infoToolStripMenuItem.Text = "Other Info";
            // 
            // copyProxyPortToolStripMenuItem1
            // 
            copyProxyPortToolStripMenuItem1.Image = Appium_Wizard.Properties.Resources.files;
            copyProxyPortToolStripMenuItem1.Name = "copyProxyPortToolStripMenuItem1";
            copyProxyPortToolStripMenuItem1.Size = new Size(168, 22);
            copyProxyPortToolStripMenuItem1.Text = "Copy Proxy Port";
            copyProxyPortToolStripMenuItem1.Click += copyProxyPortToolStripMenuItem_Click;
            // 
            // copyScreenPortToolStripMenuItem1
            // 
            copyScreenPortToolStripMenuItem1.Image = Appium_Wizard.Properties.Resources.files;
            copyScreenPortToolStripMenuItem1.Name = "copyScreenPortToolStripMenuItem1";
            copyScreenPortToolStripMenuItem1.Size = new Size(168, 22);
            copyScreenPortToolStripMenuItem1.Text = "Copy Screen Port";
            copyScreenPortToolStripMenuItem1.Click += copyScreenPortToolStripMenuItem_Click;
            // 
            // copySessionIDToolStripMenuItem1
            // 
            copySessionIDToolStripMenuItem1.Image = Appium_Wizard.Properties.Resources.files;
            copySessionIDToolStripMenuItem1.Name = "copySessionIDToolStripMenuItem1";
            copySessionIDToolStripMenuItem1.Size = new Size(168, 22);
            copySessionIDToolStripMenuItem1.Text = "Copy Session ID";
            copySessionIDToolStripMenuItem1.Click += copySessionIDToolStripMenuItem_Click;
            // 
            // copySessionURLToolStripMenuItem1
            // 
            copySessionURLToolStripMenuItem1.Image = Appium_Wizard.Properties.Resources.files;
            copySessionURLToolStripMenuItem1.Name = "copySessionURLToolStripMenuItem1";
            copySessionURLToolStripMenuItem1.Size = new Size(168, 22);
            copySessionURLToolStripMenuItem1.Text = "Copy Session URL";
            copySessionURLToolStripMenuItem1.Click += copySessionURLToolStripMenuItem_Click;
            // 
            // executionStatusSettingsToolStripMenuItem
            // 
            executionStatusSettingsToolStripMenuItem.DropDownItems.AddRange(new ToolStripItem[] { showStatusTextToolStripMenuItem, showDrawingToolStripMenuItem });
            executionStatusSettingsToolStripMenuItem.Name = "executionStatusSettingsToolStripMenuItem";
            executionStatusSettingsToolStripMenuItem.Size = new Size(205, 22);
            executionStatusSettingsToolStripMenuItem.Text = "Execution Status Settings";
            executionStatusSettingsToolStripMenuItem.ToolTipText = "Configure visual feedback during test execution";
            // 
            // showStatusTextToolStripMenuItem
            // 
            showStatusTextToolStripMenuItem.Checked = true;
            showStatusTextToolStripMenuItem.CheckOnClick = true;
            showStatusTextToolStripMenuItem.CheckState = CheckState.Checked;
            showStatusTextToolStripMenuItem.Name = "showStatusTextToolStripMenuItem";
            showStatusTextToolStripMenuItem.Size = new Size(162, 22);
            showStatusTextToolStripMenuItem.Text = "Show Status Text";
            showStatusTextToolStripMenuItem.ToolTipText = "Display execution status text in the status bar. Disable this if you experience delays during test execution.";
            showStatusTextToolStripMenuItem.Click += showStatusTextToolStripMenuItem_Click;
            // 
            // showDrawingToolStripMenuItem
            // 
            showDrawingToolStripMenuItem.Checked = true;
            showDrawingToolStripMenuItem.CheckOnClick = true;
            showDrawingToolStripMenuItem.CheckState = CheckState.Checked;
            showDrawingToolStripMenuItem.Name = "showDrawingToolStripMenuItem";
            showDrawingToolStripMenuItem.Size = new Size(162, 22);
            showDrawingToolStripMenuItem.Text = "Show Drawing";
            showDrawingToolStripMenuItem.ToolTipText = "Show visual feedback (rectangles, dots, arrows) on screen during element interactions. Disable this if you experience delays during test execution.";
            showDrawingToolStripMenuItem.Click += showDrawingToolStripMenuItem_Click;
            // 
            // RecordAndStopRecordingSteps
            // 
            RecordAndStopRecordingSteps.Alignment = ToolStripItemAlignment.Right;
            RecordAndStopRecordingSteps.DisplayStyle = ToolStripItemDisplayStyle.Image;
            RecordAndStopRecordingSteps.DropDownItems.AddRange(new ToolStripItem[] { playStepsToolStripMenuItem, playStepsWithRepetitionsToolStripMenuItem, playStepsWithDurationToolStripMenuItem, readMeToolStripMenuItem });
            RecordAndStopRecordingSteps.Image = Appium_Wizard.Properties.Resources.RecordSteps;
            RecordAndStopRecordingSteps.ImageTransparentColor = Color.Magenta;
            RecordAndStopRecordingSteps.Name = "RecordAndStopRecordingSteps";
            RecordAndStopRecordingSteps.Size = new Size(40, 28);
            RecordAndStopRecordingSteps.ToolTipText = "Record and Playback";
            RecordAndStopRecordingSteps.ButtonClick += RecordAndStopRecordingSteps_ButtonClick;
            // 
            // playStepsToolStripMenuItem
            // 
            playStepsToolStripMenuItem.Image = Appium_Wizard.Properties.Resources.play;
            playStepsToolStripMenuItem.Name = "playStepsToolStripMenuItem";
            playStepsToolStripMenuItem.Size = new Size(197, 22);
            playStepsToolStripMenuItem.Text = "Play Steps";
            playStepsToolStripMenuItem.Click += playStepsToolStripMenuItem_Click;
            // 
            // playStepsWithRepetitionsToolStripMenuItem
            // 
            playStepsWithRepetitionsToolStripMenuItem.Image = Appium_Wizard.Properties.Resources.play;
            playStepsWithRepetitionsToolStripMenuItem.Name = "playStepsWithRepetitionsToolStripMenuItem";
            playStepsWithRepetitionsToolStripMenuItem.Size = new Size(197, 22);
            playStepsWithRepetitionsToolStripMenuItem.Text = "Play Steps (Repetitions)";
            playStepsWithRepetitionsToolStripMenuItem.Click += playStepsWithRepetitionsToolStripMenuItem_Click;
            // 
            // playStepsWithDurationToolStripMenuItem
            // 
            playStepsWithDurationToolStripMenuItem.Image = Appium_Wizard.Properties.Resources.play;
            playStepsWithDurationToolStripMenuItem.Name = "playStepsWithDurationToolStripMenuItem";
            playStepsWithDurationToolStripMenuItem.Size = new Size(197, 22);
            playStepsWithDurationToolStripMenuItem.Text = "Play Steps (Duration)";
            playStepsWithDurationToolStripMenuItem.Click += playStepsWithDurationToolStripMenuItem_Click;
            // 
            // readMeToolStripMenuItem
            // 
            readMeToolStripMenuItem.Image = Appium_Wizard.Properties.Resources.readme;
            readMeToolStripMenuItem.Name = "readMeToolStripMenuItem";
            readMeToolStripMenuItem.Size = new Size(197, 22);
            readMeToolStripMenuItem.Text = "Read me";
            readMeToolStripMenuItem.Click += readMeToolStripMenuItem_Click;
            // 
            // TakeScreenshotToolStripSplitButton1
            // 
            TakeScreenshotToolStripSplitButton1.Alignment = ToolStripItemAlignment.Right;
            TakeScreenshotToolStripSplitButton1.DisplayStyle = ToolStripItemDisplayStyle.Image;
            TakeScreenshotToolStripSplitButton1.DropDownItems.AddRange(new ToolStripItem[] { recordScreenToolStripMenuItem });
            TakeScreenshotToolStripSplitButton1.Image = Appium_Wizard.Properties.Resources.screenshot;
            TakeScreenshotToolStripSplitButton1.ImageTransparentColor = Color.Magenta;
            TakeScreenshotToolStripSplitButton1.Name = "TakeScreenshotToolStripSplitButton1";
            TakeScreenshotToolStripSplitButton1.Size = new Size(40, 28);
            TakeScreenshotToolStripSplitButton1.Text = "toolStripSplitButton1";
            TakeScreenshotToolStripSplitButton1.ToolTipText = "Take Screenshot";
            TakeScreenshotToolStripSplitButton1.ButtonClick += TakeScreenshotToolStripSplitButton1_ButtonClick;
            // 
            // recordScreenToolStripMenuItem
            // 
            recordScreenToolStripMenuItem.Image = Appium_Wizard.Properties.Resources.record_button;
            recordScreenToolStripMenuItem.Name = "recordScreenToolStripMenuItem";
            recordScreenToolStripMenuItem.Size = new Size(149, 22);
            recordScreenToolStripMenuItem.Text = "Record Screen";
            recordScreenToolStripMenuItem.Click += recordScreenToolStripMenuItem_Click;
            // 
            // toolStripButton1
            // 
            toolStripButton1.Alignment = ToolStripItemAlignment.Right;
            toolStripButton1.Name = "toolStripButton1";
            toolStripButton1.Size = new Size(6, 31);
            // 
            // objectSpyButton
            // 
            objectSpyButton.Alignment = ToolStripItemAlignment.Right;
            objectSpyButton.DisplayStyle = ToolStripItemDisplayStyle.Image;
            objectSpyButton.DropDownItems.AddRange(new ToolStripItem[] { appiumInspectorToolStripMenuItem });
            objectSpyButton.Image = Appium_Wizard.Properties.Resources.search;
            objectSpyButton.ImageTransparentColor = Color.Magenta;
            objectSpyButton.Name = "objectSpyButton";
            objectSpyButton.Size = new Size(40, 28);
            objectSpyButton.Text = "Object Spy";
            objectSpyButton.ButtonClick += objectSpyButton_ButtonClick;
            // 
            // appiumInspectorToolStripMenuItem
            // 
            appiumInspectorToolStripMenuItem.Image = Appium_Wizard.Properties.Resources.appiuminspectoricon;
            appiumInspectorToolStripMenuItem.Name = "appiumInspectorToolStripMenuItem";
            appiumInspectorToolStripMenuItem.Size = new Size(177, 30);
            appiumInspectorToolStripMenuItem.Text = "Appium Inspector";
            appiumInspectorToolStripMenuItem.Click += appiumInspectorToolStripMenuItem_Click;
            // 
            // statusStrip1
            // 
            statusStrip1.BackColor = SystemColors.Control;
            statusStrip1.Items.AddRange(new ToolStripItem[] { toolStripStatusLabel });
            statusStrip1.Location = new Point(0, 324);
            statusStrip1.Name = "statusStrip1";
            statusStrip1.ShowItemToolTips = true;
            statusStrip1.Size = new Size(452, 22);
            statusStrip1.TabIndex = 3;
            statusStrip1.Text = "statusStrip1";
            // 
            // toolStripStatusLabel
            // 
            toolStripStatusLabel.AutoToolTip = true;
            toolStripStatusLabel.BackColor = Color.Transparent;
            toolStripStatusLabel.BorderStyle = Border3DStyle.Adjust;
            toolStripStatusLabel.Font = new Font("Arial Narrow", 8F);
            toolStripStatusLabel.Name = "toolStripStatusLabel";
            toolStripStatusLabel.Size = new Size(437, 17);
            toolStripStatusLabel.Spring = true;
            toolStripStatusLabel.TextAlign = ContentAlignment.MiddleLeft;
            // 
            // ScreenControl
            // 
            AutoScaleDimensions = new SizeF(7F, 15F);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(452, 377);
            Controls.Add(statusStrip1);
            Controls.Add(ScreenWebView);
            Controls.Add(toolStrip1);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            Icon = (Icon)resources.GetObject("$this.Icon");
            Margin = new Padding(2);
            MaximizeBox = false;
            Name = "ScreenControl";
            StartPosition = FormStartPosition.CenterScreen;
            Text = "ScreenControl";
            FormClosing += ScreenControl_FormClosing;
            FormClosed += ScreenControl_FormClosed;
            Shown += ScreenControl_Shown;
            ((System.ComponentModel.ISupportInitialize)ScreenWebView).EndInit();
            toolStrip1.ResumeLayout(false);
            toolStrip1.PerformLayout();
            statusStrip1.ResumeLayout(false);
            statusStrip1.PerformLayout();
            ResumeLayout(false);
            PerformLayout();
        }

        #endregion

        private Microsoft.Web.WebView2.WinForms.WebView2 ScreenWebView;
        private ToolStrip toolStrip1;
        private ToolStripButton AlwaysOnTopToolStripButton;
        private ToolStripDropDownButton toolStripDropDownButton1;
        private ToolStripMenuItem unlockToolStripMenuItem;
        private ToolStripDropDownButton MoreToolStripButton;
        private ToolStripMenuItem UnlockScreen;
        private ToolStripMenuItem manageAppsToolStripMenuItem;
        private StatusStrip statusStrip1;
        private ToolStripStatusLabel toolStripStatusLabel;
        private ToolStripSplitButton RecordAndStopRecordingSteps;
        private ToolStripMenuItem playStepsToolStripMenuItem;
        private ToolStripMenuItem playStepsWithRepetitionsToolStripMenuItem;
        private ToolStripMenuItem playStepsWithDurationToolStripMenuItem;
        private ToolStripMenuItem readMeToolStripMenuItem;
        private ToolStripMenuItem infoToolStripMenuItem;
        private ToolStripMenuItem copyProxyPortToolStripMenuItem1;
        private ToolStripMenuItem copyScreenPortToolStripMenuItem1;
        private ToolStripMenuItem copySessionIDToolStripMenuItem1;
        private ToolStripMenuItem copySessionURLToolStripMenuItem1;
        private ToolStripMenuItem deviceInfoToolStripMenuItem;
        private ToolStripMenuItem copySerialNumberToolStripMenuItem;
        private ToolStripMenuItem copyModelNumberToolStripMenuItem;
        private ToolStripMenuItem copyOSVersionToolStripMenuItem;
        private ToolStripMenuItem copyAllInfoToolStripMenuItem;
        private ToolStripMenuItem copyUDIDToolStripMenuItem;
        private ToolStripMenuItem showDeviceInfoToolStripMenuItem;
        private ToolStripMenuItem executionStatusSettingsToolStripMenuItem;
        private ToolStripMenuItem showStatusTextToolStripMenuItem;
        private ToolStripMenuItem showDrawingToolStripMenuItem;
        private ToolStripSplitButton navigationHomeSplitButton;
        private ToolStripMenuItem recentToolStripMenuItem;
        private ToolStripMenuItem backToolStripMenuItem;
        private ToolStripSplitButton TakeScreenshotToolStripSplitButton1;
        private ToolStripMenuItem recordScreenToolStripMenuItem;
        private ToolStripMenuItem launchSettingsToolStripMenuItem;
        private ToolStripMenuItem controlCenterToolStripMenuItem;
        private ToolStripSeparator toolStripSplitButton1;
        private ToolStripSeparator toolStripButton1;
        private ToolStripMenuItem viewDeviceLogsToolStripMenuItem;
        private ToolStripSplitButton objectSpyButton;
        private ToolStripMenuItem appiumInspectorToolStripMenuItem;
    }
}