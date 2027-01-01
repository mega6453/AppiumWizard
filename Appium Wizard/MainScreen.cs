using Appium_Wizard.Properties;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Newtonsoft.Json;
using NLog;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace Appium_Wizard
{
    public partial class MainScreen : Form
    {
        string? udid, DeviceName, OSVersion, OSType, selectedUDID, Model, screenWidth, screenHeight;
        public static MainScreen? main;
        string? selectedDeviceName, selectedOS, selectedDeviceStatus, selectedDeviceVersion, selectedDeviceIP, selectedDeviceModel, selectedDeviceConnection, selectedDeviceCapability;
        public static List<int> runningProcesses = new List<int>();
        public static List<int> runningProcessesPortNumbers = new List<int>();
        private int labelStartPosition; bool isUpdateAvailable;
        string? latestVersion;
        string? pendingMandatoryUpdateNotes;
        Dictionary<string, string> releaseInfo = new Dictionary<string, string>();
        public static Dictionary<string, Tuple<string, string>> DeviceInfo = new Dictionary<string, Tuple<string, string>>();
        public static Dictionary<string, int> udidProxyPort = new Dictionary<string, int>();
        public static Dictionary<string, int> udidScreenPort = new Dictionary<string, int>();
        public static bool DeviceConnectedNotification, DeviceDisconnectedNotification, ScreenshotNotification, ScreenRecordingNotification;
        public static bool alwaysOnTop;
        public static bool useScrcpy;
        //public static List<string> UDIDPreInstalledWDA = new List<string>();
        public static Dictionary<string, string> UDIDPreInstalledWDA = new Dictionary<string, string>();
        public static HashSet<string> UDIDsUsingRunWDA = new HashSet<string>(); // Devices that should use runwda command instead of launch
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        private Timer uncheckTimer; private Timer highlightTimer;
        public static Dictionary<int, WebView2> serverNumberWebView = new Dictionary<int, WebView2>();
        public static Dictionary<string, float> udidScreenDensity = new Dictionary<string, float>(); // for android
        private Timer memoryCleanupTimer;
        private Dictionary<int, Timer> webViewReloadTimers = new Dictionary<int, Timer>();
        private const int MEMORY_CLEANUP_INTERVAL = 300000; // 5 minutes
        private Screen currentScreen;
        private float currentDpi = 96f;
        private bool isInitialized = false;
        private Size lastFormSize = Size.Empty;
        private Timer resizeDebounceTimer;
        private bool isCleanupComplete = false;
        private bool isClosingInProgress = false;
        public static bool isInspectorPluginInstalled;

        private readonly ServersPanel serversPanel = new ServersPanel();

        public MainScreen()
        {
            InitializeComponent();
            Controls.Add(serversPanel);
            inspectorButtonToolTip.AutoPopDelay = 15000;
            inspectorButtonToolTip.SetToolTip(openInInspectorButton, Common.InspectorButtonToolTip);
            capabilityCopyButtonToolTip.SetToolTip(capabilityCopyButton, "Copy capabilities to clipboard");
            // Setup debounce timer
            resizeDebounceTimer = new Timer();
            resizeDebounceTimer.Interval = 200; // 200 ms debounce
            resizeDebounceTimer.Tick += ResizeDebounceTimer_Tick;

            main = this;
            // Initialize current screen tracking
            currentScreen = Screen.FromControl(this);
            using (Graphics g = this.CreateGraphics())
            {
                currentDpi = g.DpiX;
            }
            InitializeMemoryCleanupTimer();
            RefreshDeviceListView();
            this.Text = "Appium Wizard " + VersionInfo.VersionNumber;
            DeviceListColumns.Attach(listView1, 2, 3, 5,
                Properties.Resources.apple, Properties.Resources.android, Properties.Resources.usb, Properties.Resources.wifi);
            USBWatcher usb = new USBWatcher(listView1);
            usb.Start();
            labelStartPosition = this.Width - label1.Width;
            if (Common.isInternetAvailable())
            {
                releaseInfo = Common.GetLatestReleaseInfo();
            }
            InitializeWebViews();
            isInspectorPluginInstalled = LoadingScreen.isInspectorPluginInstalled;
        }
        string defaultText = "Appium Server Not Running. Go to Server->Config to start the server...";
        private async void InitializeWebViews()
        {
            await ConfigureWebView(1, server1WebView, defaultText);
            await ConfigureWebView(2, server2WebView, defaultText);
            await ConfigureWebView(3, server3WebView, defaultText);
            await ConfigureWebView(4, server4WebView, defaultText);
            await ConfigureWebView(5, server5WebView, defaultText);
        }

        private async Task ConfigureWebView(int serverNumber, WebView2 webView, string defaultText)
        {
            serverNumberWebView[serverNumber] = webView;

            // Use a dedicated user data folder to isolate from Chrome
            var userDataFolder = Path.Combine(Path.GetTempPath(), "AppiumWizard_WebView2");
            var env = await Microsoft.Web.WebView2.Core.CoreWebView2Environment.CreateAsync(userDataFolder: userDataFolder);
            await webView.EnsureCoreWebView2Async(env);

            webView.CoreWebView2.Settings.AreDevToolsEnabled = false;
            webView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            webView.CoreWebView2.Settings.AreHostObjectsAllowed = false;
            webView.CoreWebView2.Settings.IsPasswordAutosaveEnabled = false;
            webView.CoreWebView2.Settings.IsGeneralAutofillEnabled = false;

            webView.CoreWebView2.NavigationStarting += (s, e) => GC.Collect();
            webView.CoreWebView2.ContextMenuRequested += CoreWebView2_ContextMenuRequested;

            // 👇 Add blank-page detection with timer
            var reloadTimer = new Timer { Interval = 3000 }; // check every 3s
            webViewReloadTimers[serverNumber] = reloadTimer; // Store timer for cleanup

            reloadTimer.Tick += async (s, e) =>
            {
                try
                {
                    // Check if webView is still valid before accessing
                    if (webView == null || webView.IsDisposed || webView.CoreWebView2 == null)
                    {
                        reloadTimer.Stop();
                        return;
                    }

                    string content = await webView.CoreWebView2.ExecuteScriptAsync("document.body.innerText");
                    if (string.IsNullOrWhiteSpace(content) || content == "\"\"")
                    {
                        if (webView != null && !webView.IsDisposed)
                        {
                            webView.Reload();
                        }
                    }
                    else
                    {
                        reloadTimer.Stop(); // stop once valid content is loaded
                    }
                }
                catch
                {
                    // ignore errors (can happen if not ready or during shutdown)
                }
            };

            webView.CoreWebView2.NavigationCompleted += (s, e) =>
            {
                if (e.IsSuccess)
                {
                    reloadTimer.Start();
                }
            };

            if (AppiumServerSetup.portServerNumberAndFilePath.ContainsKey(serverNumber))
            {
                StartLogsServer(serverNumber);
            }
            else
            {
                SetDefaultText(webView, defaultText);
            }
        }


        private void SetDefaultText(WebView2 webView, string defaultText)
        {
            string htmlContent = $@"
                <!DOCTYPE html>
                <html>
                <head>
                    <style>
                        body {{
                            font-family: Arial, sans-serif;
                            display: flex;
                            justify-content: center;
                            align-items: center;
                            height: 100%;
                            margin: 0;
                            background-color: #f0f0f0;
                        }}
                        div {{
                            text-align: center;
                            color: #555;
                            font-size: 20px;
                        }}
                    </style>
                </head>
                <body>
                    <div>{defaultText}</div>
                </body>
                </html>";
            webView.NavigateToString(htmlContent);
        }

        private void CoreWebView2_ContextMenuRequested(object sender, CoreWebView2ContextMenuRequestedEventArgs e)
        {
            // Suppress the context menu
            e.Handled = true;
        }



        private void onFormLoad(object sender, EventArgs e)
        {
            try
            {
                try
                {
                    if (releaseInfo.ContainsKey("tag_name"))
                    {
                        latestVersion = releaseInfo["tag_name"];
                        Version thisAppVersion = new Version(VersionInfo.VersionNumber);
                        Version latestVersionObj = new Version(latestVersion.TrimStart('v', 'V'));
                        isUpdateAvailable = latestVersionObj > thisAppVersion;
                        if (isUpdateAvailable)
                        {
                            string updateMessage = "Appium Wizard new version " + latestVersion + " is available for update. Go to \"Help -> Check for updates\" to open the download page.";
                            ShowMessage(updateMessage);

                            // Check for mandatory update; the popup is shown later from MainScreen_Shown
                            if (releaseInfo.ContainsKey("body"))
                            {
                                string releaseNotes = releaseInfo["body"];
                                if (releaseNotes.Contains("(Mandatory Update)", StringComparison.OrdinalIgnoreCase))
                                {
                                    pendingMandatoryUpdateNotes = releaseNotes;
                                }
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    GoogleAnalytics.SendExceptionEvent("Check_Software_update_On_Load_VersionCheck", ex.Message);
                }
                var result = Database.QueryDataFromNotificationsTable();
                DeviceConnectedNotification = result["DeviceConnected"].Equals("Enable");
                DeviceDisconnectedNotification = result["DeviceDisconnected"].Equals("Enable");
                ScreenshotNotification = result["Screenshot"].Equals("Enable");
                ScreenRecordingNotification = result["ScreenRecording"].Equals("Enable");
                iOSExecutorToolStripMenuItem.Visible = File.Exists(FilesPath.pymd3FilePath);
                alwaysOnTop = Database.QueryDataFromAlwaysOnTopTable().Equals("Yes");
                useScrcpy = Database.QueryDataFromAndroidScreenMirroringTable();
                SetLiveExecutionStatus(Database.QueryDataFromLiveExecutionStatusTable());
                SetToastMessages(Database.QueryDataFromToastMessagesTable());
                if (alwaysOnTop)
                {
                    yesToolStripMenuItem.Image = Resources.check_mark;
                }
                else
                {
                    noToolStripMenuItem.Image = Resources.check_mark;
                }
                if (useScrcpy)
                {
                    useScrcpyMenuItem.Image = Resources.check_mark;
                }
                else
                {
                    useUiAutomator2ToolStripMenuItem.Image = Resources.check_mark;
                }
                UDIDPreInstalledWDA = Database.QueryUDIDsAndBundleIdsFromUsePreInstalledWDAList().ToDictionary();
                PerformInitialLayout();
                isInitialized = true;
            }
            catch (Exception ex)
            {
                GoogleAnalytics.SendExceptionEvent("Check_Software_update_On_Load", ex.Message);
            }

            using (Graphics g = this.CreateGraphics())
            {
                // Get the current DPI scaling factor
                float dpiX = g.DpiX / 96.0f;

                listView1.Width = (int)(DeviceListBaseWidth * dpiX);

                // Adjust Form width accordingly
                this.Width = listView1.Width + (this.Width - this.ClientSize.Width);

                SetListViewColumnWidths(dpiX);
                var size = new Size(this.Width - listView1.Width - 100, this.Height - 150);
                tabControl1.Left = listView1.Width + 50;
                tabControl1.Size = size;
                server1WebView.Size = size;
                server2WebView.Size = size;
                server3WebView.Size = size;
                server4WebView.Size = size;
                server5WebView.Size = size;
                openLogsButton.Location = new Point(tabControl1.Right - openLogsButton.Width, tabControl1.Top);
            }
            // App version is now tracked as a user property set in LoadingScreen
        }

        private const int DeviceListBaseWidth = 405; // at 96 DPI

        private void PerformInitialLayout()
        {
            using (Graphics g = this.CreateGraphics())
            {
                float dpiX = g.DpiX / 96.0f;
                currentDpi = g.DpiX;

                // Calculate sizes based on DPI
                listView1.Width = (int)(DeviceListBaseWidth * dpiX);

                // Adjust Form width accordingly
                int newFormWidth = listView1.Width + (this.Width - this.ClientSize.Width) + 50;
                this.Width = Math.Max(this.Width, newFormWidth);

                // Set column widths
                SetListViewColumnWidths(dpiX);

                // Calculate and set tab control size and position
                var size = new Size(this.ClientSize.Width - listView1.Width - 100, this.ClientSize.Height - 150);
                tabControl1.Left = listView1.Right + 20;
                tabControl1.Size = size;

                // Set WebView sizes within tab pages
                SetWebViewSizes(size);

                // Position the open logs button
                openLogsButton.Location = new Point(tabControl1.Right - openLogsButton.Width, tabControl1.Top);

                PositionServersPanel();
            }
        }

        // Fills the space below the capability box, at the same width as the device list.
        private void PositionServersPanel()
        {
            float scale = DeviceDpi / 96f;
            int top = panel1.Bottom + (int)(12 * scale);
            // The panel sets its own height to fit its rows, up to the space left in the window.
            serversPanel.MaximumSize = new Size(0, Math.Max(1, ClientSize.Height - top - (int)(10 * scale)));
            serversPanel.SetBounds(listView1.Left, top, listView1.Width, serversPanel.Height);
        }

        private void SetListViewColumnWidths(float dpiScale)
        {
            listView1.Columns[0].Width = (int)(150 * dpiScale); // Name
            listView1.Columns[1].Width = (int)(50 * dpiScale); // Version
            listView1.Columns[2].Width = (int)(80 * dpiScale); // OS
            listView1.Columns[3].Width = (int)(60 * dpiScale); // Status
            listView1.Columns[4].Width = 0; // udid
            listView1.Columns[5].Width = (int)(60 * dpiScale); // Connection
            listView1.Columns[6].Width = 0; // IP address
            listView1.Columns[7].Width = 0; // Model
        }

        private void SetWebViewSizes(Size size)
        {
            // Ensure all WebView2 controls are properly sized
            server1WebView.Size = size;
            server2WebView.Size = size;
            server3WebView.Size = size;
            server4WebView.Size = size;
            server5WebView.Size = size;

            // Force layout update
            tabControl1.PerformLayout();
            foreach (TabPage tabPage in tabControl1.TabPages)
            {
                tabPage.PerformLayout();
            }
        }
        private void ShowMessage(string message)
        {
            tableLayoutPanel1.Visible = true;
            label1.Text = message;
            label1.AutoSize = true;
            label1.Anchor = AnchorStyles.None;

            Button closeButton = new Button
            {
                Text = "X",
                AutoSize = true,
                FlatStyle = FlatStyle.Flat
            };
            closeButton.FlatAppearance.BorderSize = 0;

            tableLayoutPanel1.Width = this.Width - 50;
            tableLayoutPanel1.Controls.Clear(); // Ensure no duplicate controls
            tableLayoutPanel1.Controls.Add(label1, 0, 0);
            tableLayoutPanel1.Controls.Add(closeButton, 1, 0);

            closeButton.Click += (sender, e) =>
            {
                Controls.Remove(tableLayoutPanel1);
            };

            Controls.Add(tableLayoutPanel1);
        }

        private void ShowMandatoryUpdateNotification(string version, string releaseNotes)
        {
            try
            {
                string message = $"⚠️ CRITICAL UPDATE AVAILABLE ⚠️\n\n" +
                                $"Appium Wizard version {version} is a mandatory update with critical fixes.\n\n" +
                                $"Release Notes:\n{releaseNotes}\n\n" +
                                $"It is strongly recommended to update to this version.\n\n" +
                                $"Would you like to open the download page now?";

                var result = MessageBox.Show(message, "Critical Update Required", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);

                if (result == DialogResult.Yes)
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = "https://github.com/mega6453/AppiumWizard/releases/latest",
                            UseShellExecute = true
                        });
                        GoogleAnalytics.SendEvent("Mandatory_Update_Download_Opened", version);
                    }
                    catch (Exception ex)
                    {
                        GoogleAnalytics.SendExceptionEvent("ShowMandatoryUpdateNotification_OpenBrowser", ex.Message);
                        MessageBox.Show("Could not open browser. Please visit: https://github.com/mega6453/AppiumWizard/releases/latest",
                                      "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
                else
                {
                    GoogleAnalytics.SendEvent("Mandatory_Update_Dismissed", version);
                }
            }
            catch (Exception ex)
            {
                GoogleAnalytics.SendExceptionEvent("ShowMandatoryUpdateNotification", ex.Message);
            }
        }

        private void SafeCloseProgress(CommonProgress commonProgress)
        {
            try
            {
                if (commonProgress != null && !commonProgress.IsDisposed)
                {
                    commonProgress.Close();
                }
            }
            catch (Exception)
            {
                // Ignore exceptions when closing progress dialog during app shutdown
            }
        }

        private void MainScreen_Shown(object sender, EventArgs e)
        {
            if (pendingMandatoryUpdateNotes != null)
            {
                var notes = pendingMandatoryUpdateNotes;
                pendingMandatoryUpdateNotes = null;
                BeginInvoke(new Action(() => ShowMandatoryUpdateNotification(latestVersion ?? "", notes)));
            }
            try
            {
                iOS_Executor.selectediOSExecutor = Database.QueryDataFromiOSExecutorTable();
                iOS_Proxy.selectediOSProxyMethod = Database.QueryDataFromiOSProxyTable();
                Logger.Info("iOS_Executor.selectediOSExecutor - " + iOS_Executor.selectediOSExecutor);
                Logger.Info("iOS_Proxy.selectediOSProxyMethod - " + iOS_Proxy.selectediOSProxyMethod);
            }
            catch (Exception ex)
            {
                iOS_Executor.selectediOSExecutor = "auto";
                iOS_Proxy.selectediOSProxyMethod = "iproxy";
                Logger.Error(ex);
            }
            if (!LoadingScreen.isServerStarted)
            {
                var result = MessageBox.Show("Port " + LoadingScreen.appiumPort + " is being used by " + Common.RunNetstatAndFindProcessByPort(LoadingScreen.appiumPort).Item2 + ".\nDo you want to kill that process and start appium server in that port? ", "Error on Starting Server", MessageBoxButtons.YesNo, MessageBoxIcon.Error);
                if (result == DialogResult.Yes)
                {
                    Common.KillProcessByPortNumber(LoadingScreen.appiumPort);
                    AppiumServerSetup serverSetup = new AppiumServerSetup();
                    serverSetup.StartAppiumServer(LoadingScreen.appiumPort, 1, "appium --port " + LoadingScreen.appiumPort + " --allow-cors --allow-insecure=adb_shell");
                }
                else
                {
                    ServerConfig serverConfig = new ServerConfig();
                    serverConfig.ShowDialog();
                }
            }
            try
            {
                if (server1WebView.CoreWebView2 != null)
                {
                    server1WebView.Reload();
                }
            }
            catch (Exception)
            {
            }
            //tabControl1.SelectedIndex = 0;
            //tabControl1_SelectedIndexChanged(tabControl1, EventArgs.Empty);
            GoogleAnalytics.SendEvent("MainScreen_Shown");
        }

        private void listView1_SelectedIndexChanged(object sender, EventArgs e)
        {
            try
            {
                if (listView1.SelectedItems.Count > 0)
                {
                    ListViewItem selectedItem = listView1.SelectedItems[0];
                    selectedDeviceName = selectedItem.SubItems[0].Text;
                    selectedDeviceVersion = selectedItem.SubItems[1].Text;
                    selectedOS = selectedItem.SubItems[2].Text;
                    selectedDeviceStatus = selectedItem.SubItems[3].Text;
                    selectedUDID = selectedItem.SubItems[4].Text; // from the row, as device names need not be unique
                    selectedDeviceConnection = selectedItem.SubItems[5].Text;
                    selectedDeviceIP = selectedItem.SubItems.Count > 6 ? selectedItem.SubItems[6].Text : string.Empty;
                    selectedDeviceModel = selectedItem.SubItems.Count > 7 ? selectedItem.SubItems[7].Text : string.Empty;
                    Open.Enabled = true;
                    OpenDropDownButton.Enabled = true;
                    MoreButton.Enabled = true;
                    DeleteDevice.Enabled = true;
                    if (selectedOS.Equals("iOS"))
                    {
                        if (iOS_Executor.selectediOSExecutor.Equals("auto"))
                        {
                            if (IsIt17PlusVersion(selectedDeviceVersion)) // >17
                            {
                                //SetiOSTool(false);
                                //iOSAsyncMethods.is17Plus = true;

                                SetiOSTool(true);
                                iOSAsyncMethods.is17Plus = true;
                            }
                            else // <17
                            {
                                SetiOSTool(true);
                                iOSAsyncMethods.is17Plus = false;
                            }
                        }
                        else if (iOS_Executor.selectediOSExecutor.Equals("go"))
                        {
                            SetiOSTool(true); // use go
                        }
                        else
                        {
                            SetiOSTool(false); // use py
                        }
                    }
                    ShowCapability();
                    mandatorymsglabel.Visible = true;
                    if (selectedDeviceConnection.Equals("Wi-Fi"))
                    {
                        mandatorymsglabel.Text = "Note : It's mandatory to open the device before starting automation.\nDevice connected over Wi-Fi may be slower when compared to USB.";
                    }
                    else
                    {
                        mandatorymsglabel.Text = "Note : It's mandatory to open the device before starting automation.";
                    }
                    if (selectedDeviceStatus.Equals("Offline"))
                    {
                        Open.Enabled = false;
                        OpenDropDownButton.Enabled = false;
                        contextMenuStrip4.Items[0].Enabled = false;
                        contextMenuStrip4.Items[1].Enabled = false;
                        contextMenuStrip4.Items[2].Enabled = true; // Refresh
                        contextMenuStrip4.Items[3].Enabled = false;
                        contextMenuStrip4.Items[4].Enabled = false;
                        contextMenuStrip4.Items[5].Enabled = false;
                        contextMenuStrip4.Items[6].Enabled = false;
                        mandatorymsglabel.Visible = false;
                    }
                    else
                    {
                        Open.Enabled = true;
                        OpenDropDownButton.Enabled = true;
                        foreach (var item in contextMenuStrip4.Items)
                        {
                            if (item is ToolStripItem toolStripItem)
                            {
                                toolStripItem.Enabled = true;
                            }
                        }
                    }
                }
                else
                {
                    panel1.Visible = false;
                    capabilityLabel.Visible = false;
                    openInInspectorButton.Visible = false;
                    Open.Enabled = false;
                    OpenDropDownButton.Enabled = false;
                    DeleteDevice.Enabled = false;
                    MoreButton.Enabled = false;
                    mandatorymsglabel.Visible = false;
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
            }
        }

        public void SetiOSTool(bool useGoiOS)
        {
            if (useGoiOS) //go-iOS
            {
                iOSMethods.isGo = true;
                iOSAsyncMethods.isGo = true;
            }
            else //pymobiledevice3
            {
                iOSMethods.isGo = false;
                iOSAsyncMethods.isGo = false;
            }
        }

        public bool IsIt17PlusVersion(string version)
        {
            Version deviceVersion = new Version(version);
            Version version17Plus = new Version("17.0.0");
            if (deviceVersion >= version17Plus)
            {
                return true;
            }
            return false;
        }

        private void ShowCapability()
        {
            panel1.Visible = true;
            capabilityLabel.Visible = true;
            openInInspectorButton.Visible = true;
            string automationName = string.Empty;
            string jsonString = string.Empty;
            if (selectedOS.Equals("Android"))
            {
                automationName = "UiAutomator2";
                if (string.IsNullOrEmpty(selectedDeviceIP))
                {
                    jsonString = $@"{{
                                    ""platformName"": ""{selectedOS}"",
                                    ""appium:platformVersion"": ""{selectedDeviceVersion}"",
                                    ""appium:automationName"": ""{automationName}"",
                                    ""appium:udid"": ""{selectedUDID}""
                                }}";
                }
                else
                {
                    jsonString = $@"{{
                                    ""platformName"": ""{selectedOS}"",
                                    ""appium:platformVersion"": ""{selectedDeviceVersion}"",
                                    ""appium:automationName"": ""{automationName}"",
                                    ""appium:udid"": ""{selectedDeviceIP}""
                                }}";
                }
            }
            else
            {
                automationName = "XCUITest";
                jsonString = $@"{{
                                ""platformName"": ""{selectedOS}"",
                                ""appium:platformVersion"": ""{selectedDeviceVersion}"",
                                ""appium:automationName"": ""{automationName}"",
                                ""appium:udid"": ""{selectedUDID}""
                              }}";
            }

            selectedDeviceCapability = FormatJsonString(jsonString);
            richTextBox6.Text = selectedDeviceCapability;
        }

        private string FormatJsonString(string jsonString)
        {
            dynamic parsedJson = JsonConvert.DeserializeObject(jsonString);
            return JsonConvert.SerializeObject(parsedJson, Formatting.Indented);
        }
        private async void Open_Click(object sender, EventArgs e)
        {
            if (selectedDeviceStatus.Equals("Online"))
            {
                foreach (ScreenControl screenForm in Application.OpenForms.OfType<ScreenControl>())
                {                                           // brings foreground if opened already
                    if (screenForm.Name.Equals(selectedUDID, StringComparison.InvariantCultureIgnoreCase) | screenForm.Name.Equals(selectedDeviceIP, StringComparison.InvariantCultureIgnoreCase))
                    {
                        if (screenForm.WindowState.Equals(FormWindowState.Minimized))
                        {
                            screenForm.WindowState = FormWindowState.Normal;
                        }
                        screenForm.Activate();
                        return;
                    }
                }
                OpenDevice openDevice = new OpenDevice(selectedUDID, selectedOS, selectedDeviceVersion, selectedDeviceName, selectedDeviceConnection, selectedDeviceIP);
                var isStarted = await openDevice.StartBackgroundTasks();
                if (isStarted)
                {
                    ShowCapability();
                }
                foreach (ScreenControl screenForm in Application.OpenForms.OfType<ScreenControl>())
                {
                    //Open screen in progress class and brings foreground if opened already
                    if (screenForm.Name.Equals(selectedUDID, StringComparison.InvariantCultureIgnoreCase) | screenForm.Name.Equals(selectedDeviceIP, StringComparison.InvariantCultureIgnoreCase))
                    {
                        if (screenForm.WindowState.Equals(FormWindowState.Minimized))
                        {
                            screenForm.WindowState = FormWindowState.Normal;
                        }
                        screenForm.Activate();
                        return;
                    }
                }
            }
            else
            {
                GoogleAnalytics.SendEvent("OpenDevice_Device_Offline");
                MessageBox.Show(selectedDeviceName + " Device Offline. Please check device connectivity...", "Open Device", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            GoogleAnalytics.SendEvent("OpenDevice_Clicked");
        }

        public void addToList(string DeviceName, string OSVersion, string udid, string OS, string Model, string status, string connection, string IPAddress)
        {
            if (OS.Equals("iOS", StringComparison.InvariantCultureIgnoreCase) | OS.Equals("iPhone OS", StringComparison.InvariantCultureIgnoreCase))
            {
                SetiOSTool(true);
                OS = "iOS";
                if (IsIt17PlusVersion(OSVersion))
                {
                    Task.Run(() =>
                    {
                        iOSAsyncMethods.GetInstance().CreateTunnelGo(false);
                    });
                }
                Task.Run(() =>
                {
                    iOSMethods.GetInstance().MountImage(udid);
                });
            }
            if (DeviceName != null | DeviceName != string.Empty)
            {
                string[] item1 = { DeviceName ?? "", OSVersion, OS, status, udid, connection, IPAddress, Model };
                if (listView1.InvokeRequired)
                {
                    listView1.Invoke(new Action(() => listView1.Items.Add(new ListViewItem(item1))));
                }
                else
                {
                    listView1.Items.Add(new ListViewItem(item1));
                }
                if (string.IsNullOrEmpty(IPAddress))
                {
                    if (!DeviceInfo.ContainsKey(udid))
                    {
                        DeviceInfo.Add(udid, Tuple.Create(DeviceName, OS));
                    }
                }
                else
                {
                    if (!DeviceInfo.ContainsKey(IPAddress))
                    {
                        DeviceInfo.Add(IPAddress, Tuple.Create(DeviceName, OS));
                    }
                }

            }
            GoogleAnalytics.SendEvent("Device_Added_To_List");
        }
        public static void UpdateDeviceRowColor(ListViewItem item)
        {
            Color color = item.SubItems[3].Text == "Offline" ? SystemColors.GrayText : SystemColors.WindowText;
            // Colour each column itself, as the item colour alone only greys out the name.
            item.UseItemStyleForSubItems = false;
            foreach (ListViewItem.ListViewSubItem subItem in item.SubItems)
            {
                subItem.ForeColor = color;
            }
        }

        private static string GetiOSConnectionType(string udid, string savedConnection)
        {
            var deviceInfo = iOSMethods.GetInstance().GetDeviceInformation(udid);
            if (deviceInfo.ContainsKey("HostAttached"))
            {
                return iOSMethods.iOSConnectedVia((bool)deviceInfo["HostAttached"]);
            }
            if (deviceInfo.ContainsKey("ConnectionType"))
            {
                return deviceInfo["ConnectionType"]?.ToString() ?? "";
            }
            return savedConnection;
        }

        public void RefreshDeviceListView()
        {
            try
            {
                var devicesList = Database.QueryDataFromDevicesTable();
                string status = string.Empty;
                if (devicesList != null)
                {
                    string? previouslySelectedUDID = listView1.SelectedItems.Count > 0 ? listView1.SelectedItems[0].SubItems[4].Text : null;
                    listView1.Items.Clear();
                    foreach (var device in devicesList)
                    {
                        // The connection is detected live, as the saved one can be out of date or empty.
                        string connection = "";
                        if (device["OS"].Equals("Android"))
                        {
                            var connectedList = AndroidMethods.GetInstance().GetListOfDevicesUDID();
                            if (connectedList.Contains(device["UDID"]) | connectedList.Contains(device["IPAddress"]))
                            {
                                status = "Online";
                                // adb lists a USB device by its serial and a wireless one by its address.
                                connection = connectedList.Contains(device["UDID"]) ? "USB" : "Wi-Fi";
                            }
                            else
                            {
                                status = "Offline";
                            }
                        }
                        else
                        {
                            var connectedList = iOSMethods.GetInstance().GetListOfDevicesUDID();
                            if (connectedList.Contains(device["UDID"]))
                            {
                                status = "Online";
                                connection = GetiOSConnectionType(device["UDID"], device["Connection"]);
                            }
                            else
                            {
                                status = "Offline";
                            }
                        }
                        string[] item1 = { device["Name"], device["Version"], device["OS"], status, device["UDID"], connection, device["IPAddress"], device["Model"] };
                        UpdateDeviceRowColor(listView1.Items.Add(new ListViewItem(item1)));
                        if (!DeviceInfo.ContainsKey(device["UDID"]))
                        {
                            DeviceInfo.Add(device["UDID"], Tuple.Create(device["Name"], device["OS"]));
                        }
                    }
                    // Select the same device again, which also updates the buttons for its new status.
                    foreach (ListViewItem item in listView1.Items)
                    {
                        if (item.SubItems[4].Text == previouslySelectedUDID)
                        {
                            item.Selected = true;
                            item.Focused = true;
                            item.EnsureVisible();
                            break;
                        }
                    }
                }
            }
            catch (Exception e)
            {
                GoogleAnalytics.SendExceptionEvent("RefreshDeviceListView", e.Message);
            }
        }


        private void button1_Click(object sender, EventArgs e)
        {
            Point screenPoint = AddDevice.PointToScreen(new Point(0, AddDevice.Height));
            contextMenuStrip1.Show(screenPoint);
            //GoogleAnalytics.SendEvent("AddDevice_Clicked");
        }

        public static bool isDeviceAlreadyAdded(string udid)
        {
            bool isDeviceAvailable = false;
            var devicesList = Database.QueryDataFromDevicesTable();
            foreach (var dictionary in devicesList)
            {
                if (dictionary.ContainsValue(udid))
                {
                    isDeviceAvailable = true;
                    break;
                }
            }
            return isDeviceAvailable;
        }

        private void DeleteDevice_Click(object sender, EventArgs e)
        {
            DialogResult result = MessageBox.Show("Deleting device will interrupt any running tests.\nAre you sure you want to delete " + selectedDeviceName + " device?", "Delete Device", MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
            if (result == DialogResult.OK)
            {
                bool valueExists = false;
                var devicesList = Database.QueryDataFromDevicesTable();
                foreach (var dictionary in devicesList)
                {
                    if (dictionary.ContainsValue(selectedUDID))
                    {
                        valueExists = true;
                        break;
                    }
                }
                if (valueExists)
                {
                    Database.DeleteDataFromDevicesTable(selectedUDID);
                    Database.DeleteUDIDFromUsePreInstalledWDAList(selectedUDID);
                    UDIDPreInstalledWDA.Remove(selectedUDID);
                    if (listView1.SelectedItems.Count > 0)
                    {
                        ListViewItem selectedItem = listView1.SelectedItems[0];
                        listView1.Items.Remove(selectedItem);
                        DeviceInfo.Remove(selectedUDID);
                        OpenDevice.deviceDetails.Remove(selectedUDID);
                    }
                    if (selectedOS.Equals("Android"))
                    {
                        AndroidMethods.GetInstance().DisconnectAndroidWireless(selectedDeviceIP);
                    }
                    else
                    {
                        if (udidProxyPort.ContainsKey(selectedUDID))
                        {
                            Common.KillProcessByPortNumber(udidProxyPort[selectedUDID]);
                            udidProxyPort.Remove(selectedUDID);
                        }
                        if (udidScreenPort.ContainsKey(selectedUDID))
                        {
                            Common.KillProcessByPortNumber(udidScreenPort[selectedUDID]);
                            udidScreenPort.Remove(selectedUDID);
                        }
                    }
                    if (ScreenControl.udidScreenControl.ContainsKey(selectedUDID))
                    {
                        ScreenControl.udidScreenControl[selectedUDID].Close();
                        ScreenControl.udidScreenControl.Remove(selectedUDID);
                    }
                    DeleteDevice.Enabled = false;
                    Open.Enabled = false;
                    ToastMessage.Display(this, selectedDeviceName + " removed successfully.");
                    GoogleAnalytics.SendEvent("Device_Deleted");
                }
                else
                {
                    MessageBox.Show("Device not found.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    GoogleAnalytics.SendEvent("DeleteDevice_Device_Not_Found_Error");
                }
            }
        }


        private async void iOSToolStripMenuItem_Click(object sender, EventArgs e)
        {
            CommonProgress commonProgress = new CommonProgress();
            commonProgress.Owner = this;
            commonProgress.EnableCancel();
            commonProgress.Show();
            commonProgress.UpdateStepLabel("Detect iOS Device", "Looking for iOS device...", 10);
            List<string> deviceList = new List<string>();
            Dictionary<string, object> deviceInfo = new Dictionary<string, object>();
            try
            {
                if (!await commonProgress.RunCancellable(Task.Run(() =>
                {
                    deviceList = iOSMethods.GetInstance().GetListOfDevicesUDID();
                })))
                {
                    commonProgress.Close();
                    return;
                }

                if (deviceList.Contains("ITunes not installed"))
                {
                    commonProgress.Close();
                    var result = MessageBox.Show("Apple Mobile Device Service required for iOS automation. Please Install ITunes and try again.\n\nDo you want to download now?", "Add iOS Device", MessageBoxButtons.YesNo, MessageBoxIcon.Error);
                    GoogleAnalytics.SendEvent("iTunes_Not_Installed_Error");
                    if (result == DialogResult.Yes)
                    {
                        try
                        {
                            ProcessStartInfo psInfo = new ProcessStartInfo
                            {
                                FileName = "https://support.apple.com/en-in/HT210384",
                                UseShellExecute = true
                            };
                            Process.Start(psInfo);
                            GoogleAnalytics.SendEvent("Download_iTunes", "Yes");
                        }
                        catch (Exception exception)
                        {
                            GoogleAnalytics.SendExceptionEvent("Download_iTunes", exception.Message);
                        }
                    }
                    else
                    {
                        GoogleAnalytics.SendEvent("Download_iTunes", "No");
                    }
                }
                else
                {
                    int count = deviceList.Count;
                    if (count == 0)
                    {
                        commonProgress.Close();
                        MessageBox.Show("No iOS Device available. Please check device connectivity and make sure device is unlocked.", "Add iOS Device", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    else
                    {
                        commonProgress.UpdateStepLabel("Detect iOS Device", "Getting iOS device information...", 50);
                        for (int i = 0; i < count; i++)
                        {
                            if (!isDeviceAlreadyAdded(deviceList[i]))
                            {
                                DeviceInformation deviceInformation = new DeviceInformation(main);
                                if (!await commonProgress.RunCancellable(Task.Run(() =>
                                {
                                    deviceInfo = iOSMethods.GetInstance().GetDeviceInformation(deviceList[i]);
                                })))
                                {
                                    commonProgress.Close();
                                    return;
                                }
                                commonProgress.UpdateStepLabel("Detect iOS Device", "Getting iOS device information...", 70);
                                if (deviceInfo.Count > 0)
                                {
                                    try
                                    {
                                        if (!await commonProgress.RunCancellable(Task.Run(() =>
                                        {
                                            Model = iOSMethods.GetInstance().GetDeviceModel(deviceInfo["ProductType"]?.ToString() ?? "");
                                        })))
                                        {
                                            commonProgress.Close();
                                            return;
                                        }
                                    }
                                    catch (Exception)
                                    {
                                        Model = deviceInfo["ProductType"]?.ToString() ?? "";
                                    }
                                    commonProgress.UpdateStepLabel("Detect iOS Device", "Getting iOS device information...", 90);
                                    DeviceName = deviceInfo["DeviceName"]?.ToString().Replace("â€™", "'") ?? "";
                                    OSVersion = deviceInfo["ProductVersion"]?.ToString() ?? "";
                                    udid = deviceInfo["UniqueDeviceID"]?.ToString() ?? "";
                                    OSType = "iOS";
                                    string connectedVia = string.Empty;
                                    if (deviceInfo.ContainsKey("HostAttached"))
                                    {
                                        connectedVia = iOSMethods.iOSConnectedVia((bool)deviceInfo["HostAttached"]);
                                    }
                                    else if (deviceInfo.ContainsKey("ConnectionType"))
                                    {
                                        connectedVia = deviceInfo["ConnectionType"]?.ToString() ?? "";
                                    }
                                    else
                                    {
                                        connectedVia = "";
                                    }
                                    string[] name = { "Name", DeviceName };
                                    string[] version = { "OS", OSType };
                                    string[] os = { "Version", OSVersion };
                                    string[] UniqueDeviceID = { "Udid", udid };
                                    string[] DeviceModel = { "Model", Model };
                                    string[] Connection = { "Connection Type", connectedVia };
                                    deviceInformation.infoListView.Items.Add(new ListViewItem(name));
                                    deviceInformation.infoListView.Items.Add(new ListViewItem(os));
                                    deviceInformation.infoListView.Items.Add(new ListViewItem(version));
                                    deviceInformation.infoListView.Items.Add(new ListViewItem(DeviceModel));
                                    deviceInformation.infoListView.Items.Add(new ListViewItem(UniqueDeviceID));
                                    deviceInformation.infoListView.Items.Add(new ListViewItem(Connection));
                                    commonProgress.Close();
                                    deviceInformation.ShowDialog();
                                    GoogleAnalytics.SendEvent("DeviceInformation_iOS");
                                    break;
                                }
                            }
                            else
                            {
                                if (i == count - 1)
                                {
                                    commonProgress.Close();
                                    MessageBox.Show("No New iOS Device available. Please check device connectivity.", "Add iOS Device", MessageBoxButtons.OK, MessageBoxIcon.Information);
                                    GoogleAnalytics.SendEvent("No_iOS_Device_Available");
                                }
                            }
                        }
                    }

                }

            }
            catch (Exception ex)
            {
                commonProgress.Close();
                MessageBox.Show(ex.ToString(), "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                GoogleAnalytics.SendExceptionEvent("AddDevice_iOS_Clicked", ex.Message);
            }
        }



        private async void androidToolStripMenuItem_Click(object sender, EventArgs e)
        {
            CommonProgress commonProgress = new CommonProgress();
            commonProgress.Owner = this;
            commonProgress.EnableCancel();
            commonProgress.Show();
            commonProgress.UpdateStepLabel("Detect Android Device", "Looking for Android device...", 10);
            List<string> deviceList = new List<string>();
            Dictionary<string, string> deviceInfo = new Dictionary<string, string>();
            try
            {
                if (!await commonProgress.RunCancellable(Task.Run(() =>
                {
                    deviceList = AndroidMethods.GetInstance().GetListOfDevicesUDID();
                })))
                {
                    commonProgress.Close();
                    return;
                }
                int count = deviceList.Count;
                if (count == 0)
                {
                    commonProgress.Close();
                    MessageBox.Show("No Android Device available. Please check device connectivity.\nMake sure USB debugging option enabled in your phone's Developer options.", "Add Android Device", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else
                {
                    commonProgress.UpdateStepLabel("Detect Android Device", "Getting Android device information...", 50);
                    for (int i = 0; i < count; i++)
                    {
                        if (!isDeviceAlreadyAdded(deviceList[i]))
                        {
                            DeviceInformation deviceInformation = new DeviceInformation(main);
                            if (!await commonProgress.RunCancellable(Task.Run(() =>
                            {
                                deviceInfo = AndroidAsyncMethods.GetInstance().GetDeviceInformation(deviceList[i]);
                            })))
                            {
                                commonProgress.Close();
                                return;
                            }
                            if (deviceInfo.Count > 0)
                            {
                                commonProgress.UpdateStepLabel("Detect Android Device", "Getting Android device information...", 75);
                                udid = deviceInfo["ro.serialno"]?.ToString() ?? "";
                                OSType = "Android";
                                screenWidth = deviceInfo["Width"];
                                screenHeight = deviceInfo["Height"];
                                string Brand = string.Empty;
                                if (deviceInfo.ContainsKey("deviceName"))
                                {
                                    DeviceName = deviceInfo["deviceName"]?.ToString() ?? "";
                                }
                                else
                                {
                                    //DeviceName = deviceInfo["ro.product.model"]?.ToString() ?? "";
                                    DeviceName = "No information";
                                }
                                if (deviceInfo.ContainsKey("ro.build.version.release"))
                                {
                                    OSVersion = deviceInfo["ro.build.version.release"]?.ToString() ?? "";
                                }
                                else
                                {
                                    OSVersion = "No information";
                                }
                                if (deviceInfo.ContainsKey("ro.product.model"))
                                {
                                    Model = deviceInfo["ro.product.model"]?.ToString() ?? "";
                                }
                                else
                                {
                                    Model = "No information";
                                }
                                if (deviceInfo.ContainsKey("ro.product.product.brand"))
                                {
                                    Brand = deviceInfo["ro.product.product.brand"]?.ToString() ?? "";
                                }
                                else if (deviceInfo.ContainsKey("ro.product.vendor.brand"))
                                {
                                    Brand = deviceInfo["ro.product.vendor.brand"]?.ToString() ?? "";
                                }
                                else
                                {
                                    Brand = "No information";
                                }
                                string BrandPlusModel = Brand.Replace("\n", "") + " " + Model.Replace("\n", "");
                                string[] name = { "Name", DeviceName.Replace("\n", "") };
                                string[] os = { "OS", OSType.Replace("\n", "") };
                                string[] version = { "Version", OSVersion.Replace("\n", "") };
                                string[] UniqueDeviceID = { "Udid", udid.Replace("\n", "") };
                                BrandPlusModel = BrandPlusModel.Substring(0, 1).ToUpper() + BrandPlusModel.Substring(1);
                                string[] DeviceModel = { "Model", BrandPlusModel };
                                string[] ScreenWidth = { "Width", screenWidth };
                                string[] ScreenHeight = { "Height", screenHeight };
                                string[] Connection = { "Connection Type", "USB" };
                                deviceInformation.infoListView.Items.Add(new ListViewItem(name));
                                deviceInformation.infoListView.Items.Add(new ListViewItem(DeviceModel));
                                deviceInformation.infoListView.Items.Add(new ListViewItem(os));
                                deviceInformation.infoListView.Items.Add(new ListViewItem(version));
                                deviceInformation.infoListView.Items.Add(new ListViewItem(UniqueDeviceID));
                                deviceInformation.infoListView.Items.Add(new ListViewItem(ScreenWidth));
                                deviceInformation.infoListView.Items.Add(new ListViewItem(ScreenHeight));
                                deviceInformation.infoListView.Items.Add(new ListViewItem(Connection));
                                commonProgress.Close();
                                deviceInformation.ShowDialog();
                                GoogleAnalytics.SendEvent("DeviceInformation_Android");
                                break;
                            }
                        }
                        else
                        {
                            if (i == count - 1)
                            {
                                commonProgress.Close();
                                MessageBox.Show("No New Android Device available. Please check device connectivity.", "Add Android Device", MessageBoxButtons.OK, MessageBoxIcon.Information);
                                GoogleAnalytics.SendEvent("No_Android_Device_Available");
                            }
                        }
                    }

                }

            }
            catch (Exception ex)
            {
                commonProgress.Close();
                MessageBox.Show(ex.ToString(), "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                GoogleAnalytics.SendExceptionEvent("AddDevice_Android_Clicked", ex.Message);
            }
        }

        private void MoreButton_Click(object sender, EventArgs e)
        {
            Point screenPoint = MoreButton.PointToScreen(new Point(0, MoreButton.Height));
            contextMenuStrip4.Show(screenPoint);
        }

        private ToolTip moreButtonToolTip = new ToolTip();
        private ToolTip inspectorButtonToolTip = new ToolTip();
        private ToolTip capabilityCopyButtonToolTip = new ToolTip();
        bool isMessageDisplayed = false;
        private void MoreButton_MouseHover(object sender, EventArgs e)
        {
            if (selectedOS.Equals("iOS"))
            {
                moreButtonToolTip.SetToolTip(MoreButton, "Make sure to open the iOS device before performing any operation from More section or some operations may not work or may need admin privilege.");
            }
            else
            {
                moreButtonToolTip.SetToolTip(MoreButton, string.Empty);
            }
        }

        public static async Task InstalliOSApp(string selectedDeviceName, string selectedUDID, string filePath)
        {
            CommonProgress commonProgress = new CommonProgress();
            string fileName = Path.GetFileName(filePath);
            commonProgress.Owner = main;
            commonProgress.Show();
            Dictionary<string, string> IPAInfo = new Dictionary<string, string>();
            string bundleId = "", appName = "", version = "";
            bool isPListRead = false;
            try
            {
                await Task.Run(() =>
                {
                    commonProgress.UpdateStepLabel("Install App", "Getting IPA information...", 10);
                    IPAInfo = iOSMethods.GetInstance().GetIPAInformation(filePath);
                    commonProgress.UpdateStepLabel("Install App", "Getting IPA information...", 30);
                    bundleId = IPAInfo["CFBundleIdentifier"];
                    appName = IPAInfo["CFBundleExecutable"];
                    version = IPAInfo["CFBundleShortVersionString"] + "[" + IPAInfo["CFBundleVersion"] + "]";
                    isPListRead = true;
                });
            }
            catch (Exception)
            {
                isPListRead = false;
            }
            bool completed = false; int percent = 5; int countPercentageforPreparing = 31;
            _ = Task.Run(async () =>
            {
                commonProgress.UpdateStepLabel("Install App", "Installing " + appName + "(" + version + ")" + " into " + selectedDeviceName + "\nPercentage Completion: " + iOSAsyncMethods.installationProgress + " % ", percent);
                while (!completed)
                {
                    try
                    {
                        percent = int.Parse(iOSAsyncMethods.installationProgress);
                    }
                    catch (Exception)
                    {
                    }

                    await commonProgress.Invoke(async () =>
                    {
                        if (percent == 0)
                        {
                            commonProgress.UpdateStepLabel("Install App", "Preparing for installation. Please wait, this may take some time depending on the file size...", countPercentageforPreparing);
                            countPercentageforPreparing++;
                            await Task.Delay(1000);
                        }
                        else
                        {
                            if (isPListRead)
                            {
                                commonProgress.UpdateStepLabel("Install App", "Installing " + appName + "(" + version + ")" + " into " + selectedDeviceName + "\nPercentage Completion: " + iOSAsyncMethods.installationProgress + " % ", percent);
                            }
                            else
                            {
                                commonProgress.UpdateStepLabel("Install App", "Installing " + fileName + " into " + selectedDeviceName + "\nPercentage Completion: " + iOSAsyncMethods.installationProgress + " % ", percent);
                            }
                        }
                    });
                }
            });
            await Task.Run(() =>
            {
                iOSAsyncMethods.GetInstance().InstallApp(selectedUDID, filePath);
                completed = true;
            });
            if (iOSAsyncMethods.installationProgress.Contains("installation successful") | iOSAsyncMethods.installationProgress == "100")
            {
                commonProgress.Close();
                if (isPListRead)
                {
                    DialogResult result = MessageBox.Show("Installation Successful. Would you like to launch the app?", "Launch App", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                    if (result == DialogResult.Yes)
                    {
                        var output = iOSMethods.GetInstance().LaunchApp(selectedUDID, bundleId);
                        if (output.Contains("profile has not been explicitly trusted by the user"))
                        {
                            MessageBox.Show("Unable to launch " + appName + " because it has an invalid code signature, inadequate entitlements or its profile has not been explicitly trusted by the user.\n\nTo trust a profile on the device, go to Settings-> General-> VPN & Device Management-> Select Profile-> Trust.", "Launch Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
                            GoogleAnalytics.SendEvent("Launch_iOS_App_Profile_Not_Trusted");
                        }
                        else if (output.Contains("Process started successfully"))
                        {
                            GoogleAnalytics.SendEvent("Install_iOS_App_Launched");
                        }
                        GoogleAnalytics.SendEvent("Launch_Installed_iOS_App", "Yes");
                    }
                    else
                    {
                        GoogleAnalytics.SendEvent("Launch_Installed_iOS_App", "No");
                    }
                }
                else
                {
                    DialogResult result = MessageBox.Show("Installation Successful. Launch option not available. Please launch the app manually.", "Install App", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    GoogleAnalytics.SendEvent("Install_iOS_App_Launch_Option_NA");
                }
                GoogleAnalytics.SendEvent("Install_iOS_App_Success");

            }
            else
            {
                commonProgress.Close();
                if (iOSAsyncMethods.installationProgress.Contains("MismatchedApplicationIdentifierEntitlement"))
                {
                    MessageBox.Show("Uninstall the existing " + appName + " app and Try again...", "Intallation Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    GoogleAnalytics.SendEvent("Install_iOS_App_Failed", "MismatchedApplicationIdentifierEntitlement");
                }
                else
                {
                    MessageBox.Show(iOSAsyncMethods.installationProgress, "Intallation Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    GoogleAnalytics.SendEvent("Install_iOS_App_Failed");
                }
            }
            iOSAsyncMethods.installationProgress = "0";
            commonProgress.Close();
        }


        private async void serverSetupToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (Common.IsNodeInstalled())
            {
                ServerConfig serverSetup = new ServerConfig();
                serverSetup.Owner = this;
                await serverSetup.isServerRunning(main);
                serverSetup.ShowDialog();
            }
            else
            {
                var result = MessageBox.Show("NodeJS not installed OR not added into environment variables.\nPlease Install NodeJs and then try again.\n\nClick OK to open the Troubleshooter to fix the issues.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                if (result == DialogResult.OK)
                {
                    TroubleShooter troubleShooter = new TroubleShooter();
                    await troubleShooter.FindIssues();
                    troubleShooter.ShowDialog();
                    GoogleAnalytics.SendEvent("Server_Node_Not_Installed_Show_Trouble");
                }
                GoogleAnalytics.SendEvent("Server_Config_Node_Not_Installed");
                //var result = MessageBox.Show("NodeJS not installed OR not added into environment variables.\nPlease Install NodeJs and then try again.\n\nDo you want to download now?", "Error", MessageBoxButtons.YesNo, MessageBoxIcon.Error);
                //if (result == DialogResult.Yes)
                //{
                //    try
                //    {
                //        ProcessStartInfo psInfo = new ProcessStartInfo
                //        {
                //            FileName = "https://nodejs.org/en/download",
                //            UseShellExecute = true
                //        };
                //        Process.Start(psInfo);
                //    }
                //    catch (Exception exception)
                //    {
                //        Console.WriteLine("Exception" + exception);
                //    }
                //}
            }
            GoogleAnalytics.SendEvent("Server_Configuration_Clicked");
        }

        private void aboutToolStripMenuItem_Click(object sender, EventArgs e)
        {
            About about = new About();
            about.ShowDialog();
        }

        private void inspectorToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                if (!isInspectorPluginInstalled)
                {
                    MessageBox.Show("Inspector plugin not installed. Please install the plugin from Server->Plugins Manager and restart the appium sever.",
                                  "Inspector plugin not found",
                                  MessageBoxButtons.OK,
                                  MessageBoxIcon.Warning);
                    return;
                }
                if (!Common.TrySelectInspectorServerPort(out int selectedPort)) return;

                OpenInspector(selectedPort);
                GoogleAnalytics.SendEvent("InspectorToolStripMenuItem_Click");
            }
            catch (Exception exception)
            {
                GoogleAnalytics.SendExceptionEvent("InspectorToolStripMenuItem_Click", exception.Message);
            }
        }

        // Attaches Inspector to the device's running Appium session, or starts a new session if there is none.
        private async void openInInspectorButton_Click(object sender, EventArgs e)
        {
            try
            {
                if (string.IsNullOrEmpty(selectedDeviceCapability)) return;
                // Wireless Android devices are identified by their IP in session capabilities.
                await Common.OpenDeviceInInspector(selectedDeviceCapability, selectedUDID, selectedDeviceIP);
                GoogleAnalytics.SendEvent("OpenInInspectorButton_Click");
            }
            catch (Exception exception)
            {
                GoogleAnalytics.SendExceptionEvent("OpenInInspectorButton_Click", exception.Message);
            }
        }

        private void OpenInspector(int portNumber)
        {
            ProcessStartInfo psInfo = new ProcessStartInfo
            {
                FileName = $"http://127.0.0.1:{portNumber}/inspector",
                UseShellExecute = true
            };
            Process.Start(psInfo);
        }

        private void xCUITestToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                ProcessStartInfo psInfo = new ProcessStartInfo
                {
                    FileName = "https://appium.github.io/appium-xcuitest-driver/latest/reference/scripts/",
                    UseShellExecute = true
                };
                Process.Start(psInfo);
                GoogleAnalytics.SendEvent("XCUITestToolStripMenuItem_Click");
            }
            catch (Exception exception)
            {
                GoogleAnalytics.SendExceptionEvent("XCUITestToolStripMenuItem_Click", exception.Message);
            }
        }

        private void uIAutomatorToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                ProcessStartInfo psInfo = new ProcessStartInfo
                {
                    FileName = "https://github.com/appium/appium-uiautomator2-driver",
                    UseShellExecute = true
                };
                Process.Start(psInfo);
                GoogleAnalytics.SendEvent("UIAutomatorToolStripMenuItem_Click");
            }
            catch (Exception exception)
            {
                GoogleAnalytics.SendExceptionEvent("UIAutomatorToolStripMenuItem_Click", exception.Message);
            }
        }

        private void fAQToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                ProcessStartInfo psInfo = new ProcessStartInfo
                {
                    FileName = "https://github.com/mega6453/AppiumWizard/blob/main/TROUBLESHOOTINGGUIDE.md",
                    UseShellExecute = true
                };
                Process.Start(psInfo);
                GoogleAnalytics.SendEvent("fAQToolStripMenuItem_Click");
            }
            catch (Exception exception)
            {
                GoogleAnalytics.SendExceptionEvent("fAQToolStripMenuItem_Click", exception.Message);
            }
        }

        private async void iOSProfileManagementToolStripMenuItem_Click(object sender, EventArgs e)
        {
            CommonProgress commonProgress = new CommonProgress();
            commonProgress.Owner = this;
            commonProgress.Show();
            iOSProfileManagement iOSProfileManagement = new iOSProfileManagement();
            await iOSProfileManagement.UpdateProfilesList(commonProgress);
            iOSProfileManagement.ShowDialog();
        }

        private void listView1_MouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
            {
                if (listView1.FocusedItem != null && listView1.FocusedItem.Bounds.Contains(e.Location))
                {
                    if (contextMenuStrip2 != null)
                    {
                        contextMenuStrip2.Show(Cursor.Position);
                    }
                }
            }
        }

        private void copyUDIDToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (listView1.SelectedItems.Count > 0)
            {
                string udid = listView1.SelectedItems[0].SubItems[4].Text;
                Clipboard.SetText(udid);
                ToastMessage.Display(this, "UDID copied to clipboard");
                GoogleAnalytics.SendEvent("Copy_UDID");
            }
        }

        private async void fixInstallationToolStripMenuItem_Click(object sender, EventArgs e)
        {
            TroubleShooter troubleShooter = new TroubleShooter();
            await troubleShooter.FindIssues();
            troubleShooter.ShowDialog(this);
        }

        private void androidWiFiToolStripMenuItem_Click(object sender, EventArgs e)
        {
            AndroidWireless androidWireless = new AndroidWireless(main);
            androidWireless.ShowDialog();
        }

        private void label3_MouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
            {
                contextMenuStrip3.Show(Cursor.Position);
            }
        }

        private void rebootDeviceToolStripMenuItem_Click(object sender, EventArgs e)
        {
            var result = MessageBox.Show("Are you sure you want to Reboot the following device?\n\n" + selectedDeviceName, "Reboot Device", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (result == DialogResult.Yes)
            {
                var finalconfirm = MessageBox.Show("After rebooting, you will need to manually enter the passcode/trust the computer/allow permission to use the device with Appium Wizard. Therefore, only reboot the device if you are nearby and able to perform these operations.\n\nStill do you want to Reboot the following device?\n" + selectedDeviceName, "Reboot Device", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (finalconfirm == DialogResult.Yes)
                {
                    if (selectedOS.Equals("iOS"))
                    {
                        bool isRebooted = iOSMethods.GetInstance().RebootDevice(selectedUDID);
                        if (isRebooted)
                        {
                            MessageBox.Show("Reboot Initiated for " + selectedDeviceName + ".", "Reboot Device", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                        GoogleAnalytics.SendExceptionEvent("Reboot_iOS");
                    }
                    else
                    {
                        AndroidMethods.GetInstance().RebootDevice(selectedUDID);
                        MessageBox.Show("Reboot Initiated for " + selectedDeviceName + ".", "Reboot Device", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        GoogleAnalytics.SendExceptionEvent("Reboot_Android");
                    }
                }
                else
                {
                    GoogleAnalytics.SendExceptionEvent("Reboot_Cancelled_SecondPopup");
                }
            }
            else
            {
                GoogleAnalytics.SendExceptionEvent("Reboot_Cancelled_FirstPopup");
            }
        }

        private async void viewDeviceLogsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            GoogleAnalytics.SendEvent("viewDeviceLogsToolStripMenuItem_Click");
            await Common.ViewDeviceLogs(selectedUDID, selectedDeviceName, selectedOS);
        }

        private async void installAppToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (selectedDeviceStatus.Equals("Online"))
            {
                OpenFileDialog dialog = new OpenFileDialog();
                if (selectedOS.Equals("iOS"))
                {
                    dialog.Filter = "IPA files (*.ipa)|*.ipa";
                    dialog.Title = "Select an IPA file";

                    if (dialog.ShowDialog() == DialogResult.OK)
                    {
                        string filePath = dialog.FileName;
                        string fileName = Path.GetFileName(filePath);
                        InstalliOSApp installApp = new InstalliOSApp(selectedDeviceName, selectedUDID, filePath, fileName);
                        installApp.ShowDialog();
                    }
                }
                else
                {
                    CommonProgress commonProgress = new CommonProgress();
                    dialog.Filter = "APK files (*.apk)|*.apk";
                    dialog.Title = "Select an APK file";

                    if (dialog.ShowDialog() == DialogResult.OK)
                    {
                        string filePath = dialog.FileName;
                        string fileName = Path.GetFileName(filePath);
                        commonProgress.Text = "Install App";
                        commonProgress.Owner = this;
                        commonProgress.Show();
                        commonProgress.UpdateStepLabel("Install App", "Getting APK Information...", 20);
                        bool completed = false;
                        Dictionary<string, string> APKInfo = new Dictionary<string, string>();
                        string appName = "", packageName = "", activityName = "", version = "";
                        bool isAPKInfoRead;
                        try
                        {
                            await Task.Run(() =>
                            {
                                APKInfo = AndroidMethods.GetInstance().GetApkInformation(filePath);
                            });
                            appName = APKInfo["AppName"];
                            packageName = APKInfo["PackageName"];
                            activityName = APKInfo["ActivityName"];
                            version = APKInfo["Version"];
                            isAPKInfoRead = true;
                        }
                        catch (Exception ex)
                        {
                            GoogleAnalytics.SendExceptionEvent("GetApkInformation", ex.Message);
                            isAPKInfoRead = false;
                        }
                        bool isInstalled = false;
                        int countPercentageforPreparing = 20;
                        _ = Task.Run(async () =>
                        {
                            while (!completed)
                            {
                                await commonProgress.Invoke(async () =>
                                {
                                    if (isAPKInfoRead)
                                    {
                                        commonProgress.UpdateStepLabel("Install App", "Installing " + appName + "(" + version + ") into " + selectedDeviceName, countPercentageforPreparing);
                                    }
                                    else
                                    {
                                        commonProgress.UpdateStepLabel("Install App", "Installing " + fileName + " into " + selectedDeviceName, countPercentageforPreparing);
                                    }
                                    countPercentageforPreparing = countPercentageforPreparing + 5;
                                    await Task.Delay(1000);
                                });
                            }
                        });

                        await Task.Run(() =>
                        {
                            isInstalled = AndroidMethods.GetInstance().InstallApp(selectedUDID, filePath);
                            completed = true;
                        });

                        if (isInstalled)
                        {
                            if (isAPKInfoRead)
                            {
                                DialogResult result = MessageBox.Show("Installation Successful. Would you like to launch the app?", "Launch App", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                                if (result == DialogResult.Yes)
                                {
                                    await Task.Run(() =>
                                    {
                                        AndroidMethods.GetInstance().LaunchApp(selectedUDID, packageName, activityName);
                                    });
                                    GoogleAnalytics.SendEvent("Launch_Installed_Android_App", "Yes");
                                }
                                else
                                {
                                    GoogleAnalytics.SendEvent("Launch_Installed_Android_App", "No");
                                }
                            }
                            else
                            {
                                DialogResult result = MessageBox.Show("Installation Successful. Launch option not available. Please launch the app manually.", "Install App", MessageBoxButtons.OK, MessageBoxIcon.Information);
                                GoogleAnalytics.SendEvent("Install_Android_App_Launch_Option_NA");
                            }
                            GoogleAnalytics.SendEvent("Install_Android_App_Success");
                        }
                        commonProgress.Close();
                    }
                }
            }
            else
            {
                GoogleAnalytics.SendEvent("InstallApp_Device_Offline");
                MessageBox.Show("Please check device connectivity...", "Device Offline", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            GoogleAnalytics.SendEvent("InstallApp_Clicked");
        }

        private void refreshStatusToolStripMenuItem_Click(object sender, EventArgs e)
        {
            RefreshDeviceListView();
            GoogleAnalytics.SendEvent("Refresh_Status");
        }

        private Dictionary<string, InstalledAppsList> installedAppsForms = new Dictionary<string, InstalledAppsList>();
        private async void launchAppToolStripMenuItem_Click(object sender, EventArgs e)
        {
            string deviceKey = selectedUDID;
            if (!installedAppsForms.ContainsKey(deviceKey) || installedAppsForms[deviceKey].IsDisposed)
            {
                InstalledAppsList installedAppsList;
                if (selectedOS.Equals("Android") && selectedDeviceConnection.Equals("Wi-Fi"))
                {
                    installedAppsList = new InstalledAppsList(selectedOS, selectedDeviceIP, selectedDeviceName);
                }
                else
                {
                    installedAppsList = new InstalledAppsList(selectedOS, selectedUDID, selectedDeviceName);
                }
                await installedAppsList.GetInstalledAppsList(this);
                installedAppsForms[deviceKey] = installedAppsList;
                installedAppsList.FormClosed += (s, args) => installedAppsForms.Remove(deviceKey);
                installedAppsList.Show();
            }
            else
            {
                if (installedAppsForms[deviceKey].WindowState == FormWindowState.Minimized)
                {
                    installedAppsForms[deviceKey].WindowState = FormWindowState.Normal;
                }
                installedAppsForms[deviceKey].BringToFront();
            }
        }

        private async void takeScreenshotToolStripMenuItem_Click(object sender, EventArgs e)
        {
            SaveFileDialog saveFileDialog = new SaveFileDialog();
            saveFileDialog.Filter = "PNG Files (*.png)|*.png";
            saveFileDialog.Title = "Save PNG File";
            saveFileDialog.ShowDialog();
            // Remembered so that an old file being overwritten isn't mistaken for a new screenshot.
            DateTime previousWriteTime = File.Exists(saveFileDialog.FileName) ? File.GetLastWriteTimeUtc(saveFileDialog.FileName) : DateTime.MinValue;

            if (selectedOS.Equals("Android"))
            {
                if (saveFileDialog.FileName != "")
                {
                    CommonProgress commonProgress = new CommonProgress();
                    commonProgress.Owner = this;
                    commonProgress.Show();
                    commonProgress.UpdateStepLabel("Take Screenshot", "Please wait while taking screenshot of " + selectedDeviceName + "...");
                    string filePath = saveFileDialog.FileName;
                    try
                    {
                        await Task.Run(() =>
                        {
                            if (selectedDeviceConnection.Equals("Wi-Fi"))
                            {
                                AndroidMethods.GetInstance().TakeScreenshot(selectedDeviceIP, filePath);
                            }
                            else
                            {
                                AndroidMethods.GetInstance().TakeScreenshot(selectedUDID, filePath);
                            }
                        });
                        commonProgress.Close();
                    }
                    catch (Exception)
                    {
                        commonProgress.Close();
                        MessageBox.Show("Failed to Take Screenshot", "Take Screenshot", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    commonProgress.Close();
                    ShowScreenshotSavedToast(filePath, previousWriteTime);
                    GoogleAnalytics.SendEvent("Android_TakeScreenshot");
                }
            }
            else
            {
                if (saveFileDialog.FileName != "")
                {
                    CommonProgress commonProgress = new CommonProgress();
                    commonProgress.Owner = this;
                    commonProgress.Show();
                    commonProgress.UpdateStepLabel("Take Screenshot", "Please wait while taking screenshot of " + selectedDeviceName + "...");
                    string filePath = saveFileDialog.FileName;
                    filePath = "\"" + filePath + "\"";
                    try
                    {
                        await Task.Run(() =>
                        {
                            iOSMethods.GetInstance().TakeScreenshot(selectedUDID, filePath);
                        });
                        commonProgress.Close();
                    }
                    catch (Exception)
                    {
                        commonProgress.Close();
                        MessageBox.Show("Failed to Take Screenshot", "Take Screenshot", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    ShowScreenshotSavedToast(saveFileDialog.FileName, previousWriteTime);
                    GoogleAnalytics.SendEvent("iOS_TakeScreenshot");
                }
            }
        }

        // The capture methods don't throw on every failure, so check that the file was really written.
        private void ShowScreenshotSavedToast(string filePath, DateTime previousWriteTime)
        {
            var screenshot = new FileInfo(filePath);
            if (screenshot.Exists && screenshot.Length > 0 && screenshot.LastWriteTimeUtc != previousWriteTime)
            {
                ToastMessage.Display(this, "Screenshot saved as " + screenshot.Name);
            }
            else
            {
                ToastMessage.Display(this, "Screenshot could not be saved");
            }
        }

        private SignIPA? signIPA;
        private async void signIPAToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (signIPA == null || signIPA.IsDisposed)
            {
                CommonProgress commonProgress = new CommonProgress();
                commonProgress.Owner = this;
                commonProgress.Show();
                commonProgress.UpdateStepLabel("Load Profiles", "Please wait while fetching profiles...");
                List<string[]> profilesList = new List<string[]>();
                await Task.Run(() =>
                {
                    profilesList = iOSProfileManagement.FetchProfiles();
                });
                commonProgress.Close();
                if (profilesList.Count == 0)
                {
                    MessageBox.Show("Provisioning Profiles not found. First Import profile in Tools->iOS Profile Management and then try again.", "Provisioning Profiles not found", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    GoogleAnalytics.SendEvent("Profiles_Not_Available_Popup");
                }
                else
                {
                    signIPA = new SignIPA(profilesList);
                    signIPA.Owner = this;
                    signIPA.Show();
                }
            }
            else
            {
                if (signIPA.WindowState == FormWindowState.Minimized)
                {
                    signIPA.WindowState = FormWindowState.Normal;
                }
                signIPA.BringToFront();
            }
        }

        private void reportAnIssueToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                ProcessStartInfo psInfo = new ProcessStartInfo
                {
                    FileName = "https://github.com/mega6453/AppiumWizard/issues/new/choose",
                    UseShellExecute = true
                };
                Process.Start(psInfo);
                GoogleAnalytics.SendEvent("ReportAnIssueToolStripMenuItem_Click");
            }
            catch (Exception exception)
            {
                GoogleAnalytics.SendExceptionEvent("ReportAnIssueToolStripMenuItem_Click", exception.Message);
            }
        }

        private void startADiscussionToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                ProcessStartInfo psInfo = new ProcessStartInfo
                {
                    FileName = "https://github.com/mega6453/AppiumWizard/discussions/new/choose",
                    UseShellExecute = true
                };
                Process.Start(psInfo);
                GoogleAnalytics.SendEvent("StartADiscussionToolStripMenuItem_Click");
            }
            catch (Exception exception)
            {
                GoogleAnalytics.SendExceptionEvent("StartADiscussionToolStripMenuItem_Click", exception.Message);
            }
        }

        private async void checkForUpdatesToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Dictionary<string, string> releaseInfo = new Dictionary<string, string>();
            CommonProgress commonProgress = new CommonProgress();
            commonProgress.Owner = this;
            commonProgress.Show();
            commonProgress.UpdateStepLabel("Check for Appium Wizard updates", "Please wait while checking for updates...");
            GoogleAnalytics.SendEvent("checkForUpdatesToolStripMenuItem_Click");
            bool isInternetAvailable = false;
            await Task.Run(() =>
            {
                isInternetAvailable = Common.isInternetAvailable();
            });
            if (isInternetAvailable)
            {
                try
                {
                    await Task.Run(() =>
                    {
                        releaseInfo = Common.GetLatestReleaseInfo();
                    });
                    string tagName = releaseInfo["tag_name"];
                    string releaseNotes = releaseInfo["body"].Trim();
                    Version thisAppVersion = new Version(VersionInfo.VersionNumber);
                    Version latestVersionObj = new Version(tagName.Substring(1));

                    bool isUpdateAvailable = latestVersionObj > thisAppVersion;

                    if (isUpdateAvailable)
                    {
                        SafeCloseProgress(commonProgress);
                        var result = MessageBox.Show("Appium Wizard new version " + tagName + " is available.\n\nRelease Notes:\n" + releaseNotes + " \n\nWould you like to open the download page now?", "Check for Updates...", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                        if (result == DialogResult.Yes)
                        {
                            try
                            {
                                ProcessStartInfo psInfo = new ProcessStartInfo
                                {
                                    FileName = "https://github.com/mega6453/AppiumWizard/releases/latest",
                                    UseShellExecute = true
                                };
                                Process.Start(psInfo);
                                GoogleAnalytics.SendEvent("DownloadUpdate_Yes");
                            }
                            catch (Exception exception)
                            {
                                GoogleAnalytics.SendExceptionEvent("DownloadUpdate_Yes", exception.Message);
                            }
                        }
                        else
                        {
                            GoogleAnalytics.SendEvent("DownloadUpdate_No");
                        }
                    }
                    else
                    {
                        SafeCloseProgress(commonProgress);
                        MessageBox.Show("No new updates available at this moment. Please check again later.", "Check for Updates...", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }

                }
                catch (Exception ex)
                {
                    SafeCloseProgress(commonProgress);
                    MessageBox.Show("Failed to check update - Go to https://github.com/mega6453/AppiumWizard and check manually.", "Check for Updates...");
                    GoogleAnalytics.SendExceptionEvent("checkForUpdatesToolStripMenuItem_Click", ex.Message);
                }
            }
            else
            {
                SafeCloseProgress(commonProgress);
                MessageBox.Show("Internet connection not available. Please connect to internet and try again.", "Check for Updates...", MessageBoxButtons.OK, MessageBoxIcon.Error);
                GoogleAnalytics.SendEvent("checkForUpdatesToolStripMenuItem_Click", "No_Internet");
            }
            SafeCloseProgress(commonProgress);
        }

        private async void updaterToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Updater updater = new Updater();
            await updater.GetVersionInformation();
            updater.ShowDialog();
        }

        private void capabilityCopyButton_Click(object sender, EventArgs e)
        {
            Clipboard.SetText(selectedDeviceCapability);
            ToastMessage.Display(this, "Capability copied to clipboard");
            capabilityCopyButton.BackgroundImage = Properties.Resources.tick;
            timer1.Start();
            GoogleAnalytics.SendEvent("Copy_Capability");
        }

        private void timer1_Tick(object sender, EventArgs e)
        {
            capabilityCopyButton.BackgroundImage = Properties.Resources.files; // Replace with your image resource
            timer1.Stop();
        }

        private void serverSecurityToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                ProcessStartInfo psInfo = new ProcessStartInfo
                {
                    FileName = "https://appium.io/docs/en/latest/guides/security/",
                    UseShellExecute = true
                };
                Process.Start(psInfo);
                GoogleAnalytics.SendEvent("serverSecurityToolStripMenuItem_Click");
            }
            catch (Exception exception)
            {
                GoogleAnalytics.SendExceptionEvent("serverSecurityToolStripMenuItem_Click", exception.Message);
            }
        }

        private void cLIArgumentsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                ProcessStartInfo psInfo = new ProcessStartInfo
                {
                    FileName = "https://appium.io/docs/en/latest/cli/args/",
                    UseShellExecute = true
                };
                Process.Start(psInfo);
                GoogleAnalytics.SendEvent("cLIArgumentsToolStripMenuItem_Click");
            }
            catch (Exception exception)
            {
                GoogleAnalytics.SendExceptionEvent("cLIArgumentsToolStripMenuItem_Click", exception.Message);
            }
        }

        private void sessionCapsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                ProcessStartInfo psInfo = new ProcessStartInfo
                {
                    FileName = "https://appium.io/docs/en/latest/guides/caps/",
                    UseShellExecute = true
                };
                Process.Start(psInfo);
                GoogleAnalytics.SendEvent("sessionCapsToolStripMenuItem_Click");
            }
            catch (Exception exception)
            {
                GoogleAnalytics.SendEvent("sessionCapsToolStripMenuItem_Click", exception.Message);
            }
        }

        private void xCUITestCapsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                ProcessStartInfo psInfo = new ProcessStartInfo
                {
                    FileName = "https://appium.github.io/appium-xcuitest-driver/latest/reference/capabilities/",
                    UseShellExecute = true
                };
                Process.Start(psInfo);
                GoogleAnalytics.SendEvent("xCUITestCapsToolStripMenuItem_Click");
            }
            catch (Exception exception)
            {
                GoogleAnalytics.SendEvent("xCUITestCapsToolStripMenuItem_Click", exception.Message);
            }
        }

        private void uIAutomator2CapsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                ProcessStartInfo psInfo = new ProcessStartInfo
                {
                    FileName = "https://github.com/appium/appium-uiautomator2-driver?tab=readme-ov-file#capabilities",
                    UseShellExecute = true
                };
                Process.Start(psInfo);
                GoogleAnalytics.SendEvent("uIAutomator2CapsToolStripMenuItem_Click");
            }
            catch (Exception exception)
            {
                GoogleAnalytics.SendEvent("uIAutomator2CapsToolStripMenuItem_Click", exception.Message);
            }
        }

        private void sessionSettingsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                ProcessStartInfo psInfo = new ProcessStartInfo
                {
                    FileName = "https://appium.io/docs/en/latest/guides/settings/",
                    UseShellExecute = true
                };
                Process.Start(psInfo);
                GoogleAnalytics.SendEvent("sessionSettingsToolStripMenuItem_Click");
            }
            catch (Exception exception)
            {
                GoogleAnalytics.SendExceptionEvent("sessionSettingsToolStripMenuItem_Click", exception.Message);
            }
        }

        private void xCUITestSettingsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                ProcessStartInfo psInfo = new ProcessStartInfo
                {
                    FileName = "https://appium.github.io/appium-xcuitest-driver/latest/reference/settings/",
                    UseShellExecute = true
                };
                Process.Start(psInfo);
                GoogleAnalytics.SendEvent("xCUITestSettingsToolStripMenuItem_Click");
            }
            catch (Exception exception)
            {
                GoogleAnalytics.SendEvent("xCUITestSettingsToolStripMenuItem_Click", exception.Message);
            }
        }

        private void uIAutomator2SettingsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                ProcessStartInfo psInfo = new ProcessStartInfo
                {
                    FileName = "https://github.com/appium/appium-uiautomator2-driver?tab=readme-ov-file#settings-api",
                    UseShellExecute = true
                };
                Process.Start(psInfo);
                GoogleAnalytics.SendEvent("uIAutomator2SettingsToolStripMenuItem_Click");
            }
            catch (Exception exception)
            {
                GoogleAnalytics.SendEvent("uIAutomator2SettingsToolStripMenuItem_Click", exception.Message);
            }
        }


        private async void onFormClosing(object sender, FormClosingEventArgs e)
        {
            // If cleanup is complete, allow the form to close
            if (isCleanupComplete)
            {
                return;
            }

            // If cleanup is already in progress, cancel this close attempt
            if (isClosingInProgress)
            {
                e.Cancel = true;
                return;
            }

            // Cancel the form close and start cleanup
            e.Cancel = true;
            isClosingInProgress = true;

            CommonProgress? commonProgress = null;
            try
            {
                // Show progress dialog
                commonProgress = new CommonProgress();
                commonProgress.Owner = this;
                commonProgress.Show();
                commonProgress.UpdateStepLabel("Closing Appium Wizard", "Stopping timers...", 10);
                Application.DoEvents();

                List<Form> childFormsToClose = new List<Form>();
                try
                {
                    // Stop the memory cleanup timer
                    memoryCleanupTimer?.Stop();
                    memoryCleanupTimer?.Dispose();

                    commonProgress.UpdateStepLabel("Closing Appium Wizard", "Stopping all servers...", 20);
                    Application.DoEvents();

                    // Stop all log servers with cleanup
                    Common.StopAllServers();

                    commonProgress.UpdateStepLabel("Closing Appium Wizard", "Stopping WebView timers...", 35);
                    Application.DoEvents();

                    // Stop all WebView reload timers first
                    foreach (var kvp in webViewReloadTimers)
                    {
                        try
                        {
                            kvp.Value?.Stop();
                            kvp.Value?.Dispose();
                        }
                        catch { }
                    }
                    webViewReloadTimers.Clear();

                    commonProgress.UpdateStepLabel("Closing Appium Wizard", "Disposing WebView2 controls...", 40);
                    Application.DoEvents();

                    // Dispose WebView2 controls properly to prevent Chrome crashes
                    foreach (var kvp in serverNumberWebView)
                    {
                        var webView = kvp.Value;
                        if (webView?.CoreWebView2 != null)
                        {
                            try
                            {
                                // Stop all navigation and clear content
                                webView.CoreWebView2.Stop();
                                webView.CoreWebView2.Navigate("about:blank");
                                await Task.Delay(200);
                            }
                            catch { }

                            try
                            {
                                // Close DevTools if open
                                if (webView.CoreWebView2.IsDefaultDownloadDialogOpen)
                                {
                                    webView.CoreWebView2.CloseDefaultDownloadDialog();
                                }
                            }
                            catch { }
                        }

                        try
                        {
                            webView?.Dispose();
                        }
                        catch { }
                    }
                    serverNumberWebView.Clear();

                    commonProgress.UpdateStepLabel("Closing Appium Wizard", "Cleaning up WebView2 processes...", 60);
                    Application.DoEvents();

                    // Kill any remaining WebView2 processes to prevent interference with Chrome
                    await Task.Delay(300);
                    try
                    {
                        var currentProcessId = System.Diagnostics.Process.GetCurrentProcess().Id;
                        foreach (var process in System.Diagnostics.Process.GetProcessesByName("msedgewebview2"))
                        {
                            try
                            {
                                // Kill if it's a child process of this application
                                using (var searcher = new System.Management.ManagementObjectSearcher(
                                    $"SELECT ParentProcessId FROM Win32_Process WHERE ProcessId = {process.Id}"))
                                {
                                    foreach (System.Management.ManagementObject obj in searcher.Get())
                                    {
                                        var parentId = Convert.ToInt32(obj["ParentProcessId"]);
                                        if (parentId == currentProcessId)
                                        {
                                            process.Kill();
                                            process.WaitForExit(1000);
                                            break;
                                        }
                                    }
                                }
                            }
                            catch { }
                        }
                    }
                    catch { }

                    commonProgress.UpdateStepLabel("Closing Appium Wizard", "Stopping running processes...", 70);
                    Application.DoEvents();

                    // Let screen recordings save their files before their processes get killed
                    commonProgress.UpdateStepLabel("Closing Appium Wizard", "Saving screen recordings...", 75);
                    Application.DoEvents();
                    await Task.WhenAny(ScreenRecorder.StopAllAsync(), Task.Delay(30000));

                    // Clear server URL loaded tracking
                    serverUrlLoaded.Clear();
                    foreach (var item in runningProcesses)
                    {
                        Common.KillProcessById(item);
                    }
                    foreach (var item in runningProcessesPortNumbers)
                    {
                        Common.KillProcessByPortNumber(item);
                    }
                    foreach (var item in udidProxyPort)
                    {
                        Common.KillProcessByPortNumber(item.Value);
                    }
                    foreach (var item in udidScreenPort)
                    {
                        Common.KillProcessByPortNumber(item.Value);
                    }

                    commonProgress.UpdateStepLabel("Closing Appium Wizard", "Killing cmd.exe processes...", 80);
                    Application.DoEvents();

                    Common.KillAllExeFromAppiumWizardFolder();
                }
                catch (Exception)
                {
                }

                commonProgress.UpdateStepLabel("Closing Appium Wizard", "Closing child forms...", 90);
                Application.DoEvents();

                foreach (Form form in Application.OpenForms)
                {
                    if (form != this && form != commonProgress)
                    {
                        childFormsToClose.Add(form);
                    }
                }
                foreach (Form formToClose in childFormsToClose)
                {
                    formToClose.Close();
                }

                commonProgress.UpdateStepLabel("Closing Appium Wizard", "Performing final cleanup...", 95);
                Application.DoEvents();

                GoogleAnalytics.SendEvent("App_Closed", "Closed");
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();

                commonProgress.UpdateStepLabel("Closing Appium Wizard", "Complete!", 100);
                await Task.Delay(500);
                commonProgress.Close();
            }
            catch (Exception ex)
            {
                GoogleAnalytics.SendExceptionEvent("Exception_While_Closing_App", ex.Message);
            }
            finally
            {
                commonProgress?.Close();

                // Mark cleanup as complete and close the form
                isCleanupComplete = true;
                isClosingInProgress = false;

                // Close the form - this time it will be allowed
                this.Close();
            }
        }

        private void iOSExecutorToolStripMenuItem_Click(object sender, EventArgs e)
        {
            iOS_Executor iOS_Executor = new iOS_Executor(listView1);
            iOS_Executor.ShowDialog();
        }

        private void MainScreen_Activated(object sender, EventArgs e)
        {
            if (listView1.SelectedItems.Count > 0)
            {
                ListViewItem selectedItem = listView1.SelectedItems[0];
                selectedItem.Selected = false;
                selectedItem.Selected = true;
            }
        }

        private void iOSNativeAppsBundleToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                ProcessStartInfo psInfo = new ProcessStartInfo
                {
                    FileName = "https://support.apple.com/en-in/guide/deployment/depece748c41/web",
                    UseShellExecute = true
                };
                Process.Start(psInfo);
                GoogleAnalytics.SendEvent("iOSNativeAppsBundleToolStripMenuItem_Click");
            }
            catch (Exception exception)
            {
                GoogleAnalytics.SendEvent("iOSNativeAppsBundleToolStripMenuItem_Click", exception.Message);
            }
        }

        private void iOSProxyToolStripMenuItem_Click(object sender, EventArgs e)
        {
            iOS_Proxy proxy = new iOS_Proxy();
            proxy.ShowDialog();
        }

        private void notificationsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Notifications notifications = new Notifications();
            notifications.Owner = this;
            notifications.ShowDialog();
        }

        private void yesToolStripMenuItem_Click(object sender, EventArgs e)
        {
            alwaysOnTop = true;
            Database.UpdateDataIntoAlwaysOnTopTable("Yes");
            noToolStripMenuItem.Image = null;
            yesToolStripMenuItem.Image = Resources.check_mark;
        }

        private void noToolStripMenuItem_Click(object sender, EventArgs e)
        {
            alwaysOnTop = false;
            Database.UpdateDataIntoAlwaysOnTopTable("No");
            yesToolStripMenuItem.Image = null;
            noToolStripMenuItem.Image = Resources.check_mark;
        }

        private void enableToolStripMenuItem_Click(object sender, EventArgs e)
        {
            SetLiveExecutionStatus(true);
            Database.UpdateDataIntoLiveExecutionStatusTable(true);
            GoogleAnalytics.SendEvent("LiveExecutionStatus_Enabled");
        }

        private void disableToolStripMenuItem_Click(object sender, EventArgs e)
        {
            SetLiveExecutionStatus(false);
            Database.UpdateDataIntoLiveExecutionStatusTable(false);
            GoogleAnalytics.SendEvent("LiveExecutionStatus_Disabled");
        }

        private void SetLiveExecutionStatus(bool enabled)
        {
            AppiumServerSetup.UpdateStatusInScreenFlag = enabled;
            enableToolStripMenuItem.Image = enabled ? Resources.check_mark : null;
            disableToolStripMenuItem.Image = enabled ? null : Resources.check_mark;
            if (!enabled)
            {
                // Don't leave the last command showing on already open mirroring windows.
                foreach (var screenControl in ScreenControl.udidScreenControl.Values.ToList())
                {
                    screenControl.UpdateStatusLabel(screenControl, "");
                    screenControl.ClearDrawing();
                }
            }
        }

        private void enableToastMessagesToolStripMenuItem_Click(object sender, EventArgs e)
        {
            SetToastMessages(true);
            Database.UpdateDataIntoToastMessagesTable(true);
        }

        private void disableToastMessagesToolStripMenuItem_Click(object sender, EventArgs e)
        {
            SetToastMessages(false);
            Database.UpdateDataIntoToastMessagesTable(false);
        }

        private void SetToastMessages(bool enabled)
        {
            ToastMessage.IsEnabled = enabled;
            enableToolStripMenuItem1.Image = enabled ? Resources.check_mark : null;
            disableToolStripMenuItem1.Image = enabled ? null : Resources.check_mark;
        }

        private void usePreInstalledWDAToolStripMenuItem_Click(object sender, EventArgs e)
        {

            UsePreInstalledWDA usePreInstalledWDA = new UsePreInstalledWDA(selectedUDID, selectedDeviceName);
            usePreInstalledWDA.ShowDialog();
        }

        private void contextMenuStrip2_Opening(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (selectedOS.Equals("iOS"))
            {
                usePreInstalledWDAToolStripMenuItem.Visible = true;
                if (UDIDPreInstalledWDA.ContainsKey(selectedUDID))
                {
                    usePreInstalledWDAToolStripMenuItem.Image = Resources.check_mark;
                }
                else
                {
                    usePreInstalledWDAToolStripMenuItem.Image = null;
                }
            }
            else
            {
                usePreInstalledWDAToolStripMenuItem.Visible = false;
            }
        }

        private void pluginsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                ProcessStartInfo psInfo = new ProcessStartInfo
                {
                    FileName = "https://appium.io/docs/en/latest/ecosystem/plugins/",
                    UseShellExecute = true
                };
                Process.Start(psInfo);
                GoogleAnalytics.SendEvent("pluginsToolStripMenuItem_Click");
            }
            catch (Exception exception)
            {
                GoogleAnalytics.SendExceptionEvent("pluginsToolStripMenuItem_Click", exception.Message);
            }
        }

        private async void pluginsToolStripMenuItem1_Click(object sender, EventArgs e)
        {
            CommonProgress commonProgress = new CommonProgress();
            commonProgress.Owner = this;
            commonProgress.Show();
            Plugins plugins = new Plugins();
            await plugins.UpdatePluginList(commonProgress);
            plugins.ShowDialog();
        }

        private void openLogsFolderToolstripMenuItem_Click(object sender, EventArgs e)
        {
            Process.Start("explorer.exe", Path.GetDirectoryName(AppDomain.CurrentDomain.BaseDirectory) + "\\Resources\\Logs");
        }

        private void copyDeviceDetailsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            string deviceName = "Device Name - " + selectedDeviceName;
            string deviceOS = "Device OS - " + selectedOS;
            string deviceOSVersion = "OS Version - " + selectedDeviceVersion;
            string deviceModel = "Model - " + selectedDeviceModel;
            string udid = "UDID - " + selectedUDID;
            string deviceDetails = deviceName + "\n" + deviceOS + "\n" + deviceOSVersion + "\n" + deviceModel + "\n" + udid;
            Clipboard.SetText(deviceDetails);
            ToastMessage.Display(this, "Device details copied to clipboard");
            GoogleAnalytics.SendEvent("copyDeviceDetailsToolStripMenuItem_Click");
        }


        private void testRunnerToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (listView1.Items.Count > 0)
            {
                TestRunner testRunner = new TestRunner();
                testRunner.Show();
            }
            else
            {
                MessageBox.Show("No devices available. Add a device first and then try opening Test Runner.", "No Devices available", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void downloadWDAToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                DownloadWDA downloadWDAForm = new DownloadWDA();
                downloadWDAForm.ShowDialog(this);
                GoogleAnalytics.SendEvent("downloadWDAToolStripMenuItem_Click");
            }
            catch (Exception exception)
            {
                GoogleAnalytics.SendExceptionEvent("downloadWDAToolStripMenuItem_Click", exception.Message);
            }
        }

        private void adbCommandsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                string adbPath = Path.GetDirectoryName(FilesPath.adbFilePath);
                string windowTitle = "ADB Commands - Appium Wizard";
                string cmdArguments = $"/K \"title {windowTitle} && cd /d \"{adbPath}\" && adb\"";

                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = cmdArguments,
                    UseShellExecute = false,
                    CreateNoWindow = false,
                    WorkingDirectory = adbPath
                };
                Process.Start(psi);
                GoogleAnalytics.SendEvent("adbCommandsToolStripMenuItem_Click");
            }
            catch (Exception exception)
            {
                GoogleAnalytics.SendExceptionEvent("adbCommandsToolStripMenuItem_Click", exception.Message);
            }
        }

        private void iOSCommandsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                string iOSServerPath = Path.GetDirectoryName(FilesPath.iOSServerFilePath);
                string windowTitle = "iOS Commands - Appium Wizard";
                string cmdArguments = $"/K \"title {windowTitle} && cd /d \"{iOSServerPath}\" && doskey ios=ios.exe $* && ios.exe\"";

                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = cmdArguments,
                    UseShellExecute = false,
                    CreateNoWindow = false,
                    WorkingDirectory = iOSServerPath
                };
                Process.Start(psi);
                GoogleAnalytics.SendEvent("iOSCommandsToolStripMenuItem_Click");
            }
            catch (Exception exception)
            {
                GoogleAnalytics.SendExceptionEvent("iOSCommandsToolStripMenuItem_Click", exception.Message);
            }
        }

        private void openLogsButton_Click(object sender, EventArgs e)
        {
            try
            {
                TabPage selectedTab = tabControl1.SelectedTab;
                int selectedIndex = tabControl1.SelectedIndex;
                int serverNumber = selectedIndex + 1;
                if (AppiumServerSetup.portServerNumberAndFilePath.ContainsKey(serverNumber))
                {
                    int logsPort = StartServerAndReturnPort(serverNumber);
                    ProcessStartInfo psInfo = new ProcessStartInfo
                    {
                        FileName = "http://localhost:" + logsPort + "/index.html",
                        UseShellExecute = true
                    };
                    Process.Start(psInfo);
                }
                else
                {
                    MessageBox.Show("Appium server is not running in tab " + serverNumber + ". Please start the server and then try again. Go to Server->Config to start server.", "Server Not Running", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error occured in Starting Server logs, Please report in github with steps. Exception : " + ex.Message, "Exception in Starting Server logs", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        public int getIntervalToLoadLogs(int serverNumber)
        {
            string logLevelFromDB = Database.QueryDataFromlogLevelTable()["Server" + serverNumber];
            switch (logLevelFromDB)
            {
                case "error":
                    return 1000;
                case "info":
                    return 2000;
                case "debug":
                    return 5000;
                default:
                    return 5000;
            }
        }


        public static ConcurrentDictionary<int, bool> serverUrlLoaded = new ConcurrentDictionary<int, bool>();
        public void StartLogsServer(int serverNumber)
        {
            try
            {
                if (AppiumServerSetup.portServerNumberAndFilePath.ContainsKey(serverNumber))
                {
                    int logsPort = StartServerAndReturnPort(serverNumber);
                    string url = "http://localhost:" + logsPort + "/index.html";
                    WaitForServerToStart(url);

                    if (!serverUrlLoaded.GetOrAdd(serverNumber, false))
                    {
                        if (serverNumberWebView.ContainsKey(serverNumber))
                        {
                            LoadUrlInWebView(serverNumberWebView[serverNumber], url);
                            serverUrlLoaded[serverNumber] = true;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error($"Error starting logs server for server {serverNumber}: " + ex.Message);
                MessageBox.Show("Error occurred in Starting Server logs. Exception: " + ex.Message,
                              "Exception in Starting Server logs", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        public void UpdateWebViewDefaultText(int serverNumber)
        {
            if (serverNumberWebView.ContainsKey(serverNumber))
            {
                SetDefaultText(serverNumberWebView[serverNumber], defaultText);
                // Reset the URL loaded flag
                serverUrlLoaded.TryRemove(serverNumber, out _);
            }
        }

        private int StartServerAndReturnPort(int serverNumber)
        {
            int logsPort;
            if (!Common.serverNumberPortNumber.ContainsKey(serverNumber))
            {
                int appiumPortNumber = AppiumServerSetup.portServerNumberAndFilePath[serverNumber].Item1;
                string logFilePath = AppiumServerSetup.portServerNumberAndFilePath[serverNumber].Item2;
                string htmlFilePath = Common.GenerateHtmlWithFilePath(logFilePath, appiumPortNumber, getIntervalToLoadLogs(serverNumber));
                logsPort = Common.GetFreePort();
                _ = Task.Run(() => Common.StartServer(serverNumber, logsPort, htmlFilePath, logFilePath));
            }
            else
            {
                logsPort = Common.serverNumberPortNumber[serverNumber];
            }
            return logsPort;
        }

        private bool WaitForServerToStart(string url, int timeoutMilliseconds = 5000)
        {
            var stopwatch = Stopwatch.StartNew();
            while (stopwatch.ElapsedMilliseconds < timeoutMilliseconds)
            {
                try
                {
                    using (var client = new HttpClient())
                    {
                        var response = client.GetAsync(url).Result;
                        if (response.IsSuccessStatusCode)
                        {
                            return true; // Server is ready
                        }
                    }
                }
                catch
                {
                    // Ignore exceptions (e.g., server not started yet)
                }
                Thread.Sleep(100); // Wait for 100ms before retrying
            }
            return false; // Timeout
        }

        public void LoadUrlInWebView(WebView2 webView, string url)
        {
            if (webView.InvokeRequired)
            {
                // Marshal the call back to the UI thread
                webView.Invoke(new Action(() => LoadUrlInWebView(webView, url)));
            }
            else
            {
                try
                {
                    webView.Source = new Uri(url);
                }
                catch (UriFormatException ex)
                {
                    MessageBox.Show($"Invalid URL format: {url}\nError: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void tabControl1_SelectedIndexChanged(object sender, EventArgs e)
        {
            int appiumPortNumber, serverNumber = tabControl1.SelectedIndex + 1;
            string text = "Open logs in browser";
            if (AppiumServerSetup.portServerNumberAndFilePath.ContainsKey(serverNumber))
            {
                appiumPortNumber = AppiumServerSetup.portServerNumberAndFilePath[serverNumber].Item1;
                text = "Open logs in browser - " + appiumPortNumber;
                openLogsButton.Visible = true;
            }
            else
            {
                openLogsButton.Visible = false;
            }
            openLogsButton.Location = new Point(tabControl1.Right - openLogsButton.Width, tabControl1.Top);
            openLogsButton.Text = text;

            // Safely reload WebView if it still exists and is not disposed
            if (serverNumberWebView.ContainsKey(serverNumber) &&
                serverNumberWebView[serverNumber] != null &&
                !serverNumberWebView[serverNumber].IsDisposed)
            {
                try
                {
                    serverNumberWebView[serverNumber].Reload();
                }
                catch (ObjectDisposedException)
                {
                    // WebView was disposed during shutdown, ignore
                }
            }
        }


        public void SelectTab(int serverNumber, bool start)
        {
            int tabIndex = serverNumber - 1;
            tabControl1.SelectedIndex = tabIndex;
            UpdateOpenLogsButtonText(serverNumber, start);
        }

        public void UpdateOpenLogsButtonText(int serverNumber, bool start)
        {
            if (openLogsButton.InvokeRequired)
            {
                openLogsButton.Invoke(new Action(() => UpdateOpenLogsButtonText(serverNumber, start)));
            }
            else
            {
                int appiumPortNumber;
                if (start)
                {
                    if (AppiumServerSetup.portServerNumberAndFilePath.ContainsKey(serverNumber))
                    {
                        appiumPortNumber = AppiumServerSetup.portServerNumberAndFilePath[serverNumber].Item1;
                        string text = "Open logs in browser - " + appiumPortNumber;
                        openLogsButton.Text = text;
                        openLogsButton.Visible = true;
                    }
                }
                else
                {
                    openLogsButton.Text = "Open logs in browser";
                    openLogsButton.Visible = false;
                }
            }

            // Safely reload WebView if it still exists and is not disposed
            if (serverNumberWebView.ContainsKey(serverNumber) &&
                serverNumberWebView[serverNumber] != null &&
                !serverNumberWebView[serverNumber].IsDisposed)
            {
                try
                {
                    serverNumberWebView[serverNumber].Reload();
                }
                catch (ObjectDisposedException)
                {
                    // WebView was disposed during shutdown, ignore
                }
            }
        }

        public void UpdateTabText(int serverNumber, int portNumber, bool start)
        {
            int tabIndex = serverNumber - 1;
            if (tabControl1.InvokeRequired)
            {
                tabControl1.Invoke(new Action(() => UpdateTabText(serverNumber, portNumber, start)));
            }
            else
            {
                if (start)
                {
                    tabControl1.TabPages[tabIndex].Text = "#" + serverNumber + " - " + portNumber;
                }
                else
                {
                    tabControl1.TabPages[tabIndex].Text = "#" + serverNumber;
                }
            }
        }

        //private void tabControl1_Resize(object sender, EventArgs e)
        //{
        //    openLogsButton.Location = new Point(tabControl1.Right - openLogsButton.Width, tabControl1.Top);
        //}

        private void openLogsButton_Resize(object sender, EventArgs e)
        {
            openLogsButton.Location = new Point(tabControl1.Right - openLogsButton.Width, tabControl1.Top);
        }

        //public void UpdateWebViewDefaultText(int serverNumber)
        //{
        //    SetDefaultText(serverNumberWebView[serverNumber], defaultText);
        //}

        private async void reInitializeDeviceToolStripMenuItem_Click(object sender, EventArgs e)
        {
            string description = "Use this option in case if opening device fails. ";
            if (selectedOS.Equals("iOS"))
            {
                description += "This action will reinstall the WebDriverAgent on the " + selectedDeviceName + " and restart the device.\n\nOnce the device rebooted, unlock the device and then try to open the device again.\n\nDo you want to continue?";

            }
            else
            {
                description += "This action will reinstall the UIAutomator on the " + selectedDeviceName + " and restart the device.\n\nOnce the device rebooted, unlock the device and then try to open the device again.\n\nDo you want to continue?";
            }
            var result = MessageBox.Show(description, "Re-Initialize Device", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (result == DialogResult.Yes)
            {
                CommonProgress commonProgress = new CommonProgress();
                commonProgress.Owner = this;
                commonProgress.Show();
                if (selectedOS.Equals("iOS"))
                {
                    commonProgress.UpdateStepLabel("Re-Initialize Device", "Please wait while checking if provisioning profile available for this device...", 10);
                    if (iOSMethods.GetInstance().isProfileAvailableToSign(selectedUDID).Item1)
                    {
                        commonProgress.UpdateStepLabel("Re-Initialize Device", "Please wait while uninstalling WDA...", 20);
                        await Task.Run(() =>
                        {
                            iOSMethods.GetInstance().UninstallWDA(selectedUDID);
                        });
                        commonProgress.UpdateStepLabel("Re-Initialize Device", "Please wait while installing WDA...", 30);
                        bool isWDAInstalled = false;
                        await Task.Run(() =>
                        {
                            isWDAInstalled = iOSMethods.GetInstance().InstallWDA(selectedUDID);
                        });
                        if (isWDAInstalled)
                        {
                            commonProgress.UpdateStepLabel("Re-Initialize Device", "Please wait while Rebooting device...", 70);
                            await Task.Run(() =>
                            {
                                iOSMethods.GetInstance().RebootDevice(selectedUDID);
                            });
                            MessageBox.Show("Reboot Initiated. Once the device rebooted, unlock the device and then try to open the device again.\n\nIf possible, restart Appium Wizard also and then try opening device.", "Re-Initialize Device", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                        else
                        {
                            MessageBox.Show("Failed to install WebDriverAgent. Please check if you have valid profile in Tools->iOS profile management.\n\n Canceling Reboot step.", "Install WDA", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        }
                    }
                    else
                    {
                        MessageBox.Show("Provisioning profile not found for this device. Please check if you have valid profile in Tools->iOS profile management.\n\n Canceling Uninstalling WDA step.\n\nIf you have WDA already installed in this device, restart the device and then try opening the device.", "Re-Initialize Device", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
                else
                {
                    commonProgress.UpdateStepLabel("Re-Initialize Device", "Please wait while uninstalling uiautomator...", 10);
                    await Task.Run(() =>
                    {
                        AndroidMethods.GetInstance().UninstallUIAutomator(selectedUDID);
                    });
                    commonProgress.UpdateStepLabel("Re-Initialize Device", "Please wait while installing uiautomator...", 30);
                    await Task.Run(() =>
                    {
                        AndroidMethods.GetInstance().InstallUIAutomator(selectedUDID);
                    });
                    commonProgress.UpdateStepLabel("Re-Initialize Device", "Please wait while Rebooting device...", 70);
                    await Task.Run(() =>
                    {
                        AndroidMethods.GetInstance().RebootDevice(selectedUDID);
                    });
                    MessageBox.Show("Reboot Initiated. Once the device rebooted, unlock the device and then try to open the device again.\n\nIf possible, restart Appium Wizard also and then try opening device.", "Re-Initialize Device", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                commonProgress.Close();
            }
        }

        private void OpenDropDownButton_Click(object sender, EventArgs e)
        {
            Point screenPoint = OpenDropDownButton.PointToScreen(new Point(0, OpenDropDownButton.Height));
            openContextMenuStrip.Show(screenPoint);
        }

        private void changeLogToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                ProcessStartInfo psInfo = new ProcessStartInfo
                {
                    FileName = "https://github.com/mega6453/AppiumWizard/blob/main/CHANGELOG.md",
                    UseShellExecute = true
                };
                Process.Start(psInfo);
                GoogleAnalytics.SendEvent("changeLogToolStripMenuItem_Click");
            }
            catch (Exception exception)
            {
                GoogleAnalytics.SendExceptionEvent("changeLogToolStripMenuItem_Click", exception.Message);
            }
        }

        private void readMeToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                ProcessStartInfo psInfo = new ProcessStartInfo
                {
                    FileName = "https://github.com/mega6453/AppiumWizard/blob/main/README.md",
                    UseShellExecute = true
                };
                Process.Start(psInfo);
                GoogleAnalytics.SendEvent("readMeToolStripMenuItem_Click");
            }
            catch (Exception exception)
            {
                GoogleAnalytics.SendExceptionEvent("readMeToolStripMenuItem_Click", exception.Message);
            }
        }

        private async void restartADBServerToolStripMenuItem_Click(object sender, EventArgs e)
        {
            var result = MessageBox.Show("Restarting the ADB server may help fix issues related to Android execution. However, any tests currently running on the Android device may be interrupted.\n\nAre you sure you want to restart the ADB server ? ", "Restart ADB Server", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (result == DialogResult.Yes)
            {
                CommonProgress commonProgress = new CommonProgress();
                commonProgress.Show();
                commonProgress.Owner = this;
                commonProgress.UpdateStepLabel("Restart ADB Server", "Restarting ADB Server. Please wait...", 50);
                var isStopped = AndroidMethods.GetInstance().StopAdbServer();
                if (!isStopped)
                {
                    commonProgress.Close();
                    MessageBox.Show("Failed to stop ADB Server", "Restart ADB Server", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
                commonProgress.UpdateStepLabel("Restart ADB Server", "Restarting ADB Server. Please wait...", 75);
                var isRunning = AndroidMethods.GetInstance().StartAdbServer();
                commonProgress.Close();
                if (isRunning)
                {
                    MessageBox.Show("ADB Server restarted successfully.", "Restart ADB Server", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else
                {
                    MessageBox.Show("Failed to restart ADB Server.", "Restart ADB Server", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void unlockDeviceToolStripMenuItem_Click(object sender, EventArgs e)
        {
            EnterPassword enterPassword = new EnterPassword(selectedOS, selectedUDID, selectedDeviceName);
            enterPassword.ShowDialog();
            GoogleAnalytics.SendEvent("unlockDeviceToolStripMenuItem_Click");
        }

        private void InitializeMemoryCleanupTimer()
        {
            memoryCleanupTimer = new Timer();
            memoryCleanupTimer.Interval = MEMORY_CLEANUP_INTERVAL;
            memoryCleanupTimer.Tick += MemoryCleanupTimer_Tick;
            memoryCleanupTimer.Start();
        }

        private async void MemoryCleanupTimer_Tick(object sender, EventArgs e)
        {
            await CleanupWebViewMemory();
        }

        private async Task CleanupWebViewMemory()
        {
            try
            {
                foreach (var kvp in serverNumberWebView)
                {
                    var webView = kvp.Value;
                    if (webView?.CoreWebView2 != null && !webView.IsDisposed)
                    {
                        try
                        {
                            // Clear any accumulated DOM content
                            await webView.CoreWebView2.CallDevToolsProtocolMethodAsync("Runtime.evaluate",
                                "{\"expression\":\"if(document.getElementById('content')) { document.getElementById('content').textContent = document.getElementById('content').textContent.split('\\\\n').slice(-500).join('\\\'); }\"}");

                            // Trigger garbage collection in WebView2
                            await webView.CoreWebView2.CallDevToolsProtocolMethodAsync("HeapProfiler.collectGarbage", "{}");
                        }
                        catch (ObjectDisposedException)
                        {
                            // WebView was disposed, skip
                        }
                    }
                }

                // Force .NET garbage collection
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            }
            catch (Exception ex)
            {
                Logger.Error("Memory cleanup failed: " + ex.Message);
            }
        }

        private void showCMDToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                string serverInstalledPath = FilesPath.serverInstalledPath;
                string windowTitle = "Appium Wizard Server";
                string cmdArguments = $"/K \"title {windowTitle} && set PATH={serverInstalledPath};%PATH% && cd /d \"{serverInstalledPath}\"\"";

                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = cmdArguments,
                    UseShellExecute = false,
                    CreateNoWindow = false,
                    WorkingDirectory = serverInstalledPath
                };
                Process.Start(psi);
                GoogleAnalytics.SendEvent("showCMDToolStripMenuItem_Click");
            }
            catch (Exception ex)
            {
                GoogleAnalytics.SendExceptionEvent("showCMDToolStripMenuItem_Click", ex.Message);
            }
        }

        private void showDeviceInfoToolStripMenuItem_Click(object sender, EventArgs e)
        {
            string deviceName = "Device Name - " + selectedDeviceName;
            string deviceOS = "Device OS - " + selectedOS;
            string deviceOSVersion = "OS Version - " + selectedDeviceVersion;
            string deviceModel = "Model - " + selectedDeviceModel;
            string udid = "UDID - " + selectedUDID;
            string deviceDetails = deviceName + "\n" + deviceOS + "\n" + deviceOSVersion + "\n" + deviceModel + "\n" + udid;
            MessageBox.Show(deviceDetails, "Device Info - " + selectedDeviceName, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }


        private void MainScreen_LocationChanged(object sender, EventArgs e)
        {
            resizeDebounceTimer.Stop();
            resizeDebounceTimer.Start();
        }
        private void ResizeDebounceTimer_Tick(object sender, EventArgs e)
        {
            resizeDebounceTimer.Stop();
            ResizeWebViewToCurrentScreen();
        }

        private void RefreshLayout()
        {
            try
            {
                // Ensure tab control is positioned correctly
                tabControl1.Left = listView1.Right + 20;

                // Recalculate tab control size
                var size = new Size(this.ClientSize.Width - listView1.Width - 100, this.ClientSize.Height - 150);
                tabControl1.Size = size;

                // Update WebView sizes
                SetWebViewSizes(size);

                // Reposition open logs button
                openLogsButton.Location = new Point(tabControl1.Right - openLogsButton.Width, tabControl1.Top);

                PositionServersPanel();

                // Force refresh of all controls
                this.Invalidate(true);
                this.Update();
            }
            catch (Exception ex)
            {
                Console.WriteLine("RefreshLayout error: " + ex.Message);
            }
        }

        // Enhanced DpiChanged event handler
        private void MainScreen_DpiChanged(object sender, DpiChangedEventArgs e)
        {
            currentDpi = e.DeviceDpiNew;
            ResizeWebViewToCurrentScreen();
        }


        private void ResizeWebViewToCurrentScreen()
        {
            try
            {
                using (Graphics g = this.CreateGraphics())
                {
                    float dpiX = g.DpiX / 96f;
                    currentDpi = g.DpiX;

                    // Use screen working area for absolute sizing
                    Screen currentScreen = Screen.FromControl(this);
                    Rectangle workingArea = currentScreen.WorkingArea;

                    listView1.Width = (int)(DeviceListBaseWidth * dpiX);
                    SetListViewColumnWidths(dpiX);

                    // Calculate ideal form size absolutely based on screen working area and DPI
                    int idealFormWidth = Math.Max(800, listView1.Width + (int)(400 * dpiX));
                    int idealFormHeight = Math.Max(600, (int)(workingArea.Height * 0.6f));

                    Size idealSize = new Size(idealFormWidth, idealFormHeight);

                    // Only resize if size changed significantly (avoid tiny oscillations)
                    if (lastFormSize == Size.Empty || (Math.Abs(lastFormSize.Width - idealSize.Width) > 5 || Math.Abs(lastFormSize.Height - idealSize.Height) > 5))
                    {
                        lastFormSize = idealSize;
                        this.Size = idealSize;
                    }

                    // Resize and reposition tab control and other controls relative to client size
                    var tabControlSize = new Size(
                        Math.Max(300, this.ClientSize.Width - listView1.Width - 60),
                        Math.Max(200, this.ClientSize.Height - 100)
                    );

                    tabControl1.Left = listView1.Right + 20;
                    tabControl1.Size = tabControlSize;

                    SetWebViewSizes(tabControlSize);

                    openLogsButton.Location = new Point(tabControl1.Right - openLogsButton.Width, tabControl1.Top);

                    PositionServersPanel();

                    this.PerformLayout();
                    this.Invalidate(true);
                    this.Update();
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("ResizeWebViewToCurrentScreen error: " + ex.Message);
            }
        }

        // This is overrided method so no reference. But this is needed for screen resizing in different screens. Don't delete.
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);

            if (isInitialized && this.WindowState != FormWindowState.Minimized)
            {
                // Use BeginInvoke to ensure this happens after the resize is complete
                this.BeginInvoke(new Action(() =>
                {
                    RefreshLayout();
                }));
            }
        }

        // This is overrided method so no reference. But this is needed for screen resizing in different screens. Don't delete.
        protected override void WndProc(ref Message m)
        {
            const int WM_DPICHANGED = 0x02E0;
            if (m.Msg == WM_DPICHANGED)
            {
                var suggestedRect = (RECT)System.Runtime.InteropServices.Marshal.PtrToStructure(m.LParam, typeof(RECT));

                // Apply the suggested bounds from Windows (clamped by SetBoundsCore)
                this.SetBounds(suggestedRect.Left, suggestedRect.Top,
                               suggestedRect.Right - suggestedRect.Left,
                               suggestedRect.Bottom - suggestedRect.Top);

                // Update current DPI from Graphics
                using (Graphics g = this.CreateGraphics())
                {
                    currentDpi = g.DpiX;
                }

                // Schedule resize after DPI change
                this.BeginInvoke(new Action(() =>
                {
                    ResizeWebViewToCurrentScreen();
                }));

                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }

        // This is overrided method so no reference. But this is needed for screen resizing in different screens. Don't delete.
        protected override void SetBoundsCore(int x, int y, int width, int height, BoundsSpecified specified)
        {
            // Clamp minimum and maximum size to prevent shrinking or growing too much
            int minWidth = 800;
            int minHeight = 600;

            // Optionally clamp maximum size to current screen working area
            Screen screen = Screen.FromControl(this);
            int maxWidth = screen.WorkingArea.Width;
            int maxHeight = screen.WorkingArea.Height;

            width = Math.Max(minWidth, Math.Min(width, maxWidth));
            height = Math.Max(minHeight, Math.Min(height, maxHeight));

            base.SetBoundsCore(x, y, width, height, specified);
        }

        // Add this method to handle tab control resize
        private void tabControl1_Resize(object sender, EventArgs e)
        {
            if (isInitialized)
            {
                // Update WebView sizes when tab control is resized
                var size = new Size(tabControl1.Width, tabControl1.Height);
                SetWebViewSizes(size);

                // Update open logs button position
                openLogsButton.Location = new Point(tabControl1.Right - openLogsButton.Width, tabControl1.Top);
            }
        }

        private void useScrcpyMenuItem_Click(object sender, EventArgs e)
        {
            useScrcpy = true;
            useUiAutomator2ToolStripMenuItem.Image = null;
            useScrcpyMenuItem.Image = Resources.check_mark;
            Database.UpdateDataIntoAndroidScreenMirroringTable(true);
            GoogleAnalytics.SendEvent("UseScrcpy");
        }

        private void useUiAutomator2ToolStripMenuItem_Click(object sender, EventArgs e)
        {
            var message = "Using scrcpy is recommended. Do not change unless you encounter issues.\n" +
                          "Press Yes to set UiAutomator2, or press No to reset back to scrcpy.";
            var result = MessageBox.Show(message, "Use UiAutomator2", MessageBoxButtons.YesNo, MessageBoxIcon.Question);

            if (result == DialogResult.Yes)
            {
                useScrcpy = false; // use uiautomator2
                useScrcpyMenuItem.Image = null;
                useUiAutomator2ToolStripMenuItem.Image = Resources.check_mark;
                Database.UpdateDataIntoAndroidScreenMirroringTable(false);
                GoogleAnalytics.SendEvent("UseUiAutomator2");
            }
            else
            {
                // Reset back to scrcpy if user presses No
                useScrcpy = true;
                useUiAutomator2ToolStripMenuItem.Image = null;
                useScrcpyMenuItem.Image = Resources.check_mark;
                Database.UpdateDataIntoAndroidScreenMirroringTable(true);
                GoogleAnalytics.SendEvent("UseScrcpy");
            }
        }

        private void downloadITunesToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                ProcessStartInfo psInfo = new ProcessStartInfo
                {
                    FileName = "https://support.apple.com/en-us/docs/software/pl296",
                    UseShellExecute = true
                };
                Process.Start(psInfo);
                GoogleAnalytics.SendEvent("downloadITunesToolStripMenuItem_Click");
            }
            catch (Exception exception)
            {
                GoogleAnalytics.SendEvent("downloadITunesToolStripMenuItem_Click", exception.Message);
            }
        }

        private void downloadPlatformToolsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                ProcessStartInfo psInfo = new ProcessStartInfo
                {
                    FileName = "https://developer.android.com/tools/releases/platform-tools",
                    UseShellExecute = true
                };
                Process.Start(psInfo);
                GoogleAnalytics.SendEvent("downloadPlatformToolsToolStripMenuItem_Click");
            }
            catch (Exception exception)
            {
                GoogleAnalytics.SendEvent("downloadPlatformToolsToolStripMenuItem_Click", exception.Message);
            }
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }
    }
}
