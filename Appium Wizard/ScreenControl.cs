using Appium_Wizard.Properties;
using Microsoft.VisualBasic;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using NLog;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Appium_Wizard
{
    public partial class ScreenControl : Form
    {
        public string sessionId = "", tempSessionId = "", URL;
        int pressX; int pressY; int moveToX; int moveToY;
        int x, y, width, height;
        private Point pressStartPoint;
        private DateTime pressStartTime;
        private const int PressThresholdMilliseconds = 500;
        public string IPAddress = "127.0.0.1";
        public string deviceName, udid, OSType, OSVersion, deviceModel;
        public int screenPort, proxyPort;
        public static Dictionary<string, ScreenControl> udidScreenControl = new Dictionary<string, ScreenControl>();
        public static Dictionary<string, string> deviceSessionId = new Dictionary<string, string>();
        public static Dictionary<string, WebView2> webview2 = new Dictionary<string, WebView2>();
        public static Dictionary<string, Tuple<int, int>> devicePorts = new Dictionary<string, Tuple<int, int>>();
        string canvasFunction = string.Empty;
        string canvasFunctionID = string.Empty;
        string color = "#FF0000";
        int lineWidth = 2;
        public bool isAndroid;
        private List<ScreenAction> recordedActions = new List<ScreenAction>();
        private bool isRecordingSteps = false;
        private DateTime? lastRecordedActionTime;
        private const int MinRecordedDelayMs = 500; // Shorter pauses are not worth saving as a wait
        public string sessionURL = string.Empty;
        public int screenDensity = 0;
        public string deviceSerialNumber;
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        public bool useScrcpy = false;
        private DateTime lastStatusUpdateTime = DateTime.MinValue;
        private string lastStatusText = "";

        // Per-instance execution status settings
        public bool ShowExecutionStatusText { get; set; } = true;
        public bool ShowExecutionDrawing { get; set; } = true;

        // Size the form is locked to once SetupScreenSharing() sets it (see MinimumSize/
        // MaximumSize there, which stop Windows Snap from resizing the window on drag/drop).
        private Size _lockedSize = Size.Empty;

        // Set when the form closes so the UIAutomator2 session loop stops polling the device.
        private volatile bool sessionLoopStopped = false;

        // UIAutomator2 mode: set while the device connection is down so a "Reconnecting" message replaces the stream.
        private volatile bool connectionLost = false;
        private Label reconnectLabel;

        // Polls the MJPEG stream until it starts sending data, or the timeout (seconds) passes.
        private void WaitForStream(int timeoutSeconds)
        {
            var deadline = DateTime.Now.AddSeconds(timeoutSeconds);
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
            while (DateTime.Now < deadline && !sessionLoopStopped)
            {
                try
                {
                    using var response = client.GetAsync($"http://{IPAddress}:{screenPort}", HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
                    if (response.IsSuccessStatusCode)
                    {
                        Logger.Info("Screen stream is ready again");
                        return;
                    }
                }
                catch (Exception)
                {
                }
                Thread.Sleep(1000);
            }
            Logger.Warn("Screen stream did not become ready within " + timeoutSeconds + "s");
        }

        // WebView2 is a native window and draws over WinForms controls, so swap it out instead of overlaying.
        private void ShowReconnecting(bool show)
        {
            try
            {
                if (IsDisposed || reconnectLabel == null || ScreenWebView == null)
                {
                    return;
                }
                if (InvokeRequired)
                {
                    BeginInvoke(new Action(() => ShowReconnecting(show)));
                    return;
                }
                ScreenWebView.Visible = !show;
                reconnectLabel.Visible = show;
                if (show)
                {
                    reconnectLabel.BringToFront();
                }
            }
            catch (Exception)
            {
            }
        }

        public ScreenControl(string os, string Version, string udid, int width, int height, string session, string selectedDeviceName, int proxyPort, int screenPort, string deviceModel, bool useScrcpy = true)
        {
            InitializeComponent();
            SetInspectorToolTip();
            this.OSType = os;
            this.OSVersion = Version;
            this.udid = udid;
            this.width = width;
            this.height = height;
            sessionId = session;
            this.deviceName = selectedDeviceName;
            this.proxyPort = proxyPort;
            this.deviceModel = deviceModel;
            this.useScrcpy = useScrcpy;
            udidScreenControl.TryAdd(udid, this);
            this.screenPort = screenPort;
            if (devicePorts.ContainsKey(udid))
            {
                devicePorts[udid] = new Tuple<int, int>(screenPort, proxyPort);
            }
            else
            {
                devicePorts.Add(udid, new Tuple<int, int>(screenPort, proxyPort));
            }

            if (OSType.Equals("Android"))
            {
                screenDensity = (int)AndroidMethods.GetInstance().GetScreenDensity(udid);
                isAndroid = true;
                deviceSerialNumber = udid;
            }
            else
            {
                isAndroid = false;
                deviceSerialNumber = iOSMethods.GetInstance().GetDeviceSerialNumber(udid);
            }
            if (isAndroid && useScrcpy)
            {
                infoToolStripMenuItem.Visible = false;
            }
            else
            {
                tempSessionId = session;
                URL = "http://" + IPAddress + ":" + proxyPort;
                ScreenWebView = new WebView2();
                if (deviceSessionId.ContainsKey(udid))
                {
                    deviceSessionId[udid] = session;
                }
                else
                {
                    deviceSessionId.Add(udid, session);
                }
                if (!webview2.ContainsKey(udid))
                {
                    webview2.Add(udid, ScreenWebView);
                }
                else
                {
                    webview2[udid] = ScreenWebView;
                }
                reconnectLabel = new Label
                {
                    Location = new Point(0, 0),
                    Size = new Size(width, height),
                    ForeColor = Color.White,
                    BackColor = Color.Black,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Font = new Font("Segoe UI", 11f),
                    Text = "Connection to the device was lost.\nReconnecting, please wait...\n\nThis can take up to 20 seconds.",
                    Visible = false
                };
                Controls.Add(reconnectLabel);
                Task.Run(() =>
                {
                    while (!sessionLoopStopped)
                    {
                        sessionId = GetSessionID();
                        sessionURL = URL + "/session/" + sessionId;
                        // Back online after a drop: always reload the stream, even if the session id is unchanged,
                        // because the port forwards were re-created and the old stream connection is dead.
                        bool recovered = connectionLost && !sessionId.Equals("nosession");
                        if (recovered)
                        {
                            // The stream server needs a few seconds after the session is recreated; reloading earlier gives a blank page.
                            WaitForStream(20);
                            connectionLost = false;
                        }
                        if (OSType.Equals("Android"))
                        {
                            try
                            {
                                BeginInvoke(new Action(() =>
                                {
                                    if (recovered)
                                    {
                                        ShowReconnecting(false);
                                    }
                                    if (recovered || tempSessionId != sessionId)
                                    {
                                        try
                                        {
                                            ScreenWebView.EnsureCoreWebView2Async();
                                            ScreenWebView.Reload();
                                            tempSessionId = sessionId;
                                        }
                                        catch (Exception)
                                        {
                                        }
                                    }
                                }));
                            }
                            catch (Exception)
                            {
                            }
                        }
                        Thread.Sleep(1000);
                    }
                });
                Logger.Info("Initialization completed");
                this.KeyPreview = true;
            }
        }

        public void UpdateStatusLabel(ScreenControl screenControl, string actualText)
        {
            try
            {
                // Check if status text is enabled for this instance
                if (!screenControl.ShowExecutionStatusText)
                {
                    return;
                }

                // Throttle rapid updates to prevent UI thread overload
                // Skip if same text is being set within 30ms (prevents backlog during rapid element finds)
                var now = DateTime.Now;
                if (actualText == lastStatusText && (now - lastStatusUpdateTime).TotalMilliseconds < 30)
                {
                    return;
                }

                lastStatusText = actualText;
                lastStatusUpdateTime = now;

                // Truncate very long text (like UiSelector) to avoid UI rendering overhead
                string displayText = actualText;
                string tooltipText = actualText;
                if (actualText.Length > 100)
                {
                    displayText = actualText.Substring(0, 97) + "...";
                }

                // Use fire-and-forget pattern to avoid queuing up UI thread
                // This prevents backlog when there are rapid element finds
                if (!screenControl.IsDisposed && screenControl.IsHandleCreated)
                {
                    try
                    {
                        screenControl.BeginInvoke(new Action(() =>
                        {
                            try
                            {
                                if (!toolStripStatusLabel.IsDisposed)
                                {
                                    toolStripStatusLabel.Text = displayText;
                                    toolStripStatusLabel.ToolTipText = tooltipText;
                                }
                            }
                            catch { }
                        }));
                    }
                    catch { }
                }
            }
            catch (Exception)
            {
            }
        }


        public async Task SetupScreenSharing()
        {
            if (MainScreen.alwaysOnTop)
            {
                this.TopMost = true;
            }
            else
            {
                this.TopMost = false;
            }
            AlwaysOnTopToolStripButton.BackColor = this.TopMost ? Color.DarkGreen : SystemColors.Control;

            this.ClientSize = new Size(width, height + toolStrip1.Height + statusStrip1.Height);
            this.FormBorderStyle = FormBorderStyle.FixedSingle;
            this.Text = deviceName + "[v" + OSVersion + "]";
            _lockedSize = this.Size;
            // Windows Snap resizes a window by calling SetWindowPos directly — that bypasses
            // SetBoundsCore (which only intercepts .NET-initiated resizes), so it can't be
            // stopped there. Snap does, however, compute its target rect within the window's
            // Minimum/MaximumSize constraints. Pinning both to the same locked size leaves no
            // size for Windows to snap into, so dropping the window on a snap zone only moves
            // it instead of resizing it.
            this.MinimumSize = _lockedSize;
            this.MaximumSize = _lockedSize;
            InitializeWebView();
            if (OSType.Equals("iOS"))
            {
                backToolStripMenuItem.Visible = false;
            }
            toolStrip1.Refresh();
            statusStrip1.Refresh();
            Activate();
            Logger.Info("Before loading screen...");
            // Await the asynchronous LoadScreen method
            await LoadScreen(udid, screenPort);
        }

        public async Task LoadScreen(string udid, int screenPort)
        {
            if (useScrcpy)
            {
                await InitializeScrcpy();
                return;
            }
            ScreenWebView = webview2[udid];
            if (Controls.Contains(ScreenWebView))
            {
                Controls.Remove(ScreenWebView);
                ScreenWebView = new WebView2();
                InitializeWebView();
                webview2[udid] = ScreenWebView;
            }

            string imageUrl = $"http://{IPAddress}:{screenPort}";
            int imageWidth = width;
            int imageHeight = height;
            var htmlContent = $@"
                        <html>
                            <head>
                                <meta http-equiv='cache-control' content='no-cache, no-store, must-revalidate' />
                                <meta http-equiv='pragma' content='no-cache' />
                                <meta http-equiv='expires' content='0' />
                                <style>
                                    body {{
                                        margin: 0;
                                        padding: 0;
                                    }}
                                    img {{
                                        display: block;
                                        max-width: 100%;
                                        height: auto;
                                        margin: 0;
                                        padding: 0;
                                    }}
                                </style>
                            </head>
                            <body>
                                <img src=""{imageUrl}"" alt=""Screen Mirroring failed"" width={imageWidth} height={imageHeight}
                                     onerror=""setTimeout(function(){{ this.src='{imageUrl}?t=' + Date.now(); }}.bind(this), 1500)"">
                            </body>
                        </html>
                    ";

            await ScreenWebView.EnsureCoreWebView2Async();

            var tcs = new TaskCompletionSource<bool>();

            ScreenWebView.CoreWebView2.NavigationCompleted += (sender, args) =>
            {
                if (args.IsSuccess)
                {
                    tcs.TrySetResult(true);
                }
                else
                {
                    tcs.TrySetException(new Exception($"Navigation failed with error code {args.WebErrorStatus}"));
                }
            };

            try
            {
                Logger.Info("Starting NavigateToString...");
                ScreenWebView.NavigateToString(htmlContent);
            }
            catch (Exception ex)
            {
                string tempFilePath = Path.GetTempFileName() + ".html";
                File.WriteAllText(tempFilePath, htmlContent);
                ScreenWebView.CoreWebView2.Navigate(tempFilePath);
                Logger.Error(ex, "NavigateToString exception");
            }
            try
            {
                await tcs.Task; // Wait for navigation to complete
            }
            catch (Exception ex)
            {
                screenControlButtons(false);
                Logger.Error(ex, "Wait for navigation to complete exception");
                return;
            }

            screenControlButtons(true);
            GoogleAnalytics.SendEvent("LoadScreen");
        }

        public async void LoadDeviceDisconnected(string udid)
        {
            ScreenWebView = webview2[udid];
            string htmlContent = @"<!DOCTYPE html>
                                    <html>
                                    <head>
                                        <style>
                                            body {
                                                display: flex;
                                                justify-content: center;
                                                align-items: center;
                                                height: 100vh;
                                                margin: 0;
                                                background-color: #f0f0f0;
                                            }
                                            h3 {
                                                font-size: 24px;
                                                font-weight: bold;
                                                animation: colorChange 2s infinite;
                                            }
                                            @keyframes colorChange {
                                                0% { color: red; }
                                                50% { color: blue; }
                                                100% { color: green; }
                                            }
                                        </style>
                                    </head>
                                    <body>
                                        <h3>Device disconnected</h3>
                                    </body>
                                    </html>";

            await ScreenWebView.EnsureCoreWebView2Async();
            try
            {
                ScreenWebView.NavigateToString(htmlContent);
            }
            catch (Exception ex)
            {
                string tempFilePath = Path.GetTempFileName() + ".html";
                File.WriteAllText(tempFilePath, htmlContent);
                ScreenWebView.CoreWebView2.Navigate(tempFilePath);
                Logger.Error(ex, "NavigateToString exception");
            }
            screenControlButtons(false);
            GoogleAnalytics.SendEvent("LoadDeviceDisconnected");
        }

        private void screenControlButtons(bool enable)
        {
            backToolStripMenuItem.Enabled = enable;
            controlCenterToolStripMenuItem.Enabled = enable;
            navigationHomeSplitButton.Enabled = enable;
            TakeScreenshotToolStripSplitButton1.Enabled = enable;
            launchSettingsToolStripMenuItem.Enabled = enable;
            MoreToolStripButton.Enabled = enable;
            recordScreenToolStripMenuItem.Enabled = enable;
            inspectorButton.Enabled = enable;
            recentToolStripMenuItem.Enabled = enable;
            RecordAndStopRecordingSteps.Enabled = enable;
        }

        private async void InitializeWebView()
        {
            if (useScrcpy)
            {
                return;
            }
            SetWebViewSize(width, height);
            canvasFunction = JavaScripts.DrawRectangleOnCanvas();
            var env = await CoreWebView2Environment.CreateAsync(null, null, null);
            ScreenWebView.CoreWebView2InitializationCompleted += InitializationCompleted;
            await ScreenWebView.EnsureCoreWebView2Async(env);
            Controls.Add(ScreenWebView);
        }

        private async void InitializationCompleted(object? sender, CoreWebView2InitializationCompletedEventArgs e)
        {
            if (e.IsSuccess)
            {
                var canvasFunctionID = await
                    ScreenWebView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(canvasFunction);
            }
        }

        private void SetWebViewSize(int width, int height)
        {
            ScreenWebView.Width = width;
            ScreenWebView.Height = height + toolStrip1.Height + statusStrip1.Height;
        }

        private void GetMouseCoordinate(object sender, MouseEventArgs e)
        {
            x = e.X;
            y = e.Y;
        }


        public void WebView_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                pressStartPoint = e.Location;
                pressStartTime = DateTime.Now;
                pressX = pressStartPoint.X;
                pressY = pressStartPoint.Y;
            }
        }

        public async void WebView_MouseUp(object sender, MouseEventArgs e)
        {
            moveToX = e.Location.X;
            moveToY = e.Location.Y;

            try
            {
                int swipeThreshold = 50; // Minimum distance in pixels to qualify as a swipe or drag-drop
                int longPressThresholdMs = 800; // Duration in ms to qualify as long press
                int dragDropThresholdMs = 1000; // Duration in ms to qualify as drag-drop

                // Calculate deltas
                int deltaX = moveToX - pressX;
                int deltaY = moveToY - pressY;

                // Calculate press duration
                var pressDuration = (DateTime.Now - pressStartTime).TotalMilliseconds;

                // Calculate distance moved (Euclidean)
                double distance = Math.Sqrt(deltaX * deltaX + deltaY * deltaY);

                if (e.Button == MouseButtons.Left)
                {
                    bool isStationary = distance < swipeThreshold;
                    string gesture = isStationary
                        ? (pressDuration >= longPressThresholdMs ? "Long press on coordinates" : "Click on coordinates")
                        : (pressDuration >= dragDropThresholdMs ? "Drag and drop on coordinates" : "Swipe on coordinates");
                    RecordAction(new ScreenAction
                    {
                        ActionType = gesture,
                        X = pressX,
                        Y = pressY,
                        EndX = moveToX,
                        EndY = moveToY
                    }, pressStartTime);
                }

                if (distance < swipeThreshold)
                {
                    // Movement small enough for tap or long press
                    if (pressDuration >= longPressThresholdMs)
                    {
                        // Long press
                        if (isAndroid)
                        {
                            await Task.Run(() =>
                            {
                                AndroidMethods.GetInstance().LongPress(udid, pressX, pressY);
                            });
                            GoogleAnalytics.SendEvent("LongPress_Screen", "Android");
                        }
                        else
                        {
                            await Task.Run(() =>
                            {
                                iOSAPIMethods.LongPress(URL, sessionId, pressX, pressY);
                            });
                            GoogleAnalytics.SendEvent("LongPress_Screen", "iOS");
                        }
                    }
                    else
                    {
                        // Tap
                        if (isAndroid)
                        {
                            await Task.Run(() =>
                            {
                                AndroidMethods.GetInstance().Tap(udid, pressX, pressY);
                            });
                            GoogleAnalytics.SendEvent("Tap_Screen", "Android");
                        }
                        else
                        {
                            await Task.Run(() =>
                            {
                                iOSAPIMethods.Tap(URL, sessionId, pressX, pressY);
                            });
                            GoogleAnalytics.SendEvent("Tap_Screen", "iOS");
                        }
                    }
                    return;
                }
                else
                {
                    // Movement exceeds swipe threshold - decide swipe or drag-drop based on duration

                    if (pressDuration >= dragDropThresholdMs)
                    {
                        // Treat as drag-drop
                        if (isAndroid)
                        {
                            await Task.Run(() =>
                            {
                                return AndroidAPIMethods.DragDrop(udid, sessionId, proxyPort, pressX, pressY, moveToX, moveToY, speed: 1000);
                            });
                            GoogleAnalytics.SendEvent("DragDrop_Screen", "Android");
                        }
                        else
                        {
                            await Task.Run(() =>
                            {
                                iOSAPIMethods.DragDrop(URL, sessionId, pressX, pressY, moveToX, moveToY);
                            });
                            GoogleAnalytics.SendEvent("DragDrop_Screen", "iOS");
                        }
                    }
                    else
                    {
                        // Treat as swipe
                        int waitDuration = 300;

                        if (isAndroid)
                        {
                            await Task.Run(() =>
                            {
                                AndroidMethods.GetInstance().SwipeForScreenControl(udid, pressX, pressY, moveToX, moveToY, waitDuration);
                            });
                            GoogleAnalytics.SendEvent("SwipeScreen", "Android");
                        }
                        else
                        {
                            await Task.Run(() =>
                            {
                                iOSAPIMethods.Swipe(URL, sessionId, pressX, pressY, moveToX, moveToY, waitDuration);
                            });
                            GoogleAnalytics.SendEvent("SwipeScreen", "iOS");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Exception in WebView_MouseUp");
            }
        }

        public async void SendKeys(object sender, KeyPressEventArgs e)
        {
            try
            {
                string text = e.KeyChar.ToString();
                RecordAction(new ScreenAction
                {
                    ActionType = "Send Text Without Element",
                    Text = text
                }, DateTime.Now);
                if (OSType.Equals("iOS"))
                {
                    await Task.Run(() =>
                    {
                        iOSAPIMethods.SendText(URL, sessionId, text);
                    });
                    GoogleAnalytics.SendEvent("SendKeys", "iOS");
                }
                else
                {
                    await Task.Run(() =>
                    {
                        AndroidMethods.GetInstance().SendText(udid, text);
                    });
                    GoogleAnalytics.SendEvent("SendKeys", "Android");
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Exception in SendKeys");
            }
        }

        public string GetSessionID()
        {
            if (OSType.Equals("iOS"))
            {
                try
                {
                    string sessionId = iOSAPIMethods.GetWDASessionID(URL);
                    if (sessionId.Equals("nosession"))
                    {
                        return CreateSession();
                    }
                    else
                    {
                        return sessionId;
                    }
                }
                catch (Exception)
                {
                    try
                    {
                        return CreateSession();
                    }
                    catch (Exception ex)
                    {
                        Logger.Error(ex, "Exception in CreateSession");
                        return "nosession";
                    }
                }
            }
            else
            {
                try
                {
                    sessionId = AndroidAPIMethods.GetSessionID(proxyPort);
                    if (sessionId.Equals("nosession"))
                    {
                        if (!connectionLost)
                        {
                            connectionLost = true;
                            ShowReconnecting(true);
                        }
                        // A locked wireless device can drop its adb connection; bring it back before restarting UIAutomator.
                        // If its port changed, the alias map makes every later "-s udid" command use the new address.
                        AndroidMethods.GetInstance().EnsureWirelessDeviceConnected(udid);
                        if (!AndroidMethods.GetInstance().GetListOfDevicesUDID().Contains(AndroidMethods.ResolveAddress(udid)))
                        {
                            return "nosession";
                        }
                        // adb forward rules are lost with the connection, so always re-create them.
                        AndroidMethods.GetInstance().StartAndroidProxyServer(proxyPort, 6790, udid);
                        AndroidMethods.GetInstance().StartAndroidProxyServer(screenPort, 7810, udid);

                        // After a connection drop the UIAutomator process can still be alive but no longer serve the
                        // screen stream, so always restart it fully instead of reusing it.
                        Logger.Info("Restarting UIAutomator after connection loss : " + udid);
                        AndroidMethods.GetInstance().StopUIAutomator(udid);
                        AndroidAsyncMethods.GetInstance().StartUIAutomatorServer(udid);
                        AndroidMethods.GetInstance().StartAndroidProxyServer(proxyPort, 6790, udid);
                        AndroidMethods.GetInstance().StartAndroidProxyServer(screenPort, 7810, udid);

                        // The server needs a few seconds to start accepting session requests.
                        sessionId = "nosession";
                        for (int i = 0; i < 10 && sessionId.Equals("nosession") && !sessionLoopStopped; i++)
                        {
                            Thread.Sleep(1500);
                            try
                            {
                                sessionId = CreateSession();
                            }
                            catch (Exception)
                            {
                                sessionId = "nosession";
                            }
                        }
                        return sessionId;
                    }
                    else
                    {
                        return sessionId;
                    }
                }
                catch (Exception)
                {
                    try
                    {
                        return CreateSession();
                    }
                    catch (Exception ex)
                    {
                        Logger.Error(ex, "Exception in CreateSession");
                        return "nosession";
                    }
                }
            }
        }

        public string CreateSession()
        {
            if (OSType.Equals("iOS"))
            {
                return iOSAPIMethods.CreateWDASession(proxyPort);
            }
            else
            {
                return AndroidAPIMethods.CreateSession(proxyPort);
            }
        }

        private async void HomeButton_Click(object sender, EventArgs e)
        {
            RecordAction(new ScreenAction { ActionType = "Home" }, DateTime.Now);

            await Task.Run(() =>
            {
                if (OSType.Equals("iOS"))
                {
                    iOSAPIMethods.GoToHome(proxyPort);
                    GoogleAnalytics.SendEvent("HomeButton_Click", "iOS");
                }
                else
                {
                    AndroidMethods.GetInstance().GoToHome(udid);
                    GoogleAnalytics.SendEvent("HomeButton_Click", "Android");
                }
            });
        }
        private async void BackButton_Click(object sender, EventArgs e)
        {
            RecordAction(new ScreenAction { ActionType = "Back" }, DateTime.Now);
            await Task.Run(() =>
            {
                AndroidMethods.GetInstance().Back(udid);
            });
            GoogleAnalytics.SendEvent("BackButton_Click");
        }
        private void AlwaysOnTop_Click(object sender, EventArgs e)
        {
            this.TopMost = !this.TopMost;
            //buttonAlwaysOnTop.Text = this.TopMost ? "Disable Always on Top" : "Enable Always on Top";
            AlwaysOnTopToolStripButton.BackColor = this.TopMost ? Color.DarkGreen : SystemColors.Control;

            // Synchronize overlay TopMost state
            if (scrcpyOverlayForm != null && !scrcpyOverlayForm.IsDisposed)
            {
                scrcpyOverlayForm.TopMost = this.TopMost;
            }
            GoogleAnalytics.SendEvent("AlwaysOnTop_Click");
        }

        bool isControlCenterOpen = false;
        private async void controlCenter_Click(object sender, EventArgs e)
        {
            await Task.Run(() =>
            {
                if (OSType.Equals("iOS"))
                {
                    if (isControlCenterOpen == false)
                    {
                        iOSAPIMethods.OpenControlCenter(URL, sessionId, width, height);
                        //controlCenter.Text = "Close Control Center";
                        isControlCenterOpen = true;
                    }
                    else
                    {
                        iOSAPIMethods.CloseControlCenter(URL, sessionId, width);
                        //controlCenter.Text = "Open Control Center";
                        isControlCenterOpen = false;
                    }
                    GoogleAnalytics.SendEvent("controlCenter_Click", "iOS");
                }
                else
                {
                    if (isControlCenterOpen == false)
                    {
                        AndroidMethods.GetInstance().OpenNotification(udid);
                        //controlCenter.Text = "Close Control Center";
                        isControlCenterOpen = true;
                    }
                    else
                    {
                        AndroidMethods.GetInstance().CloseNotification(udid);
                        //controlCenter.Text = "Open Control Center";
                        isControlCenterOpen = false;
                    }
                    GoogleAnalytics.SendEvent("controlCenter_Click", "Android");
                }
            });
        }

        private void ScreenControl_FormClosing(object sender, FormClosingEventArgs e)
        {
            sessionLoopStopped = true;
            stopExecution = true; // Stop any steps playback still running
            _ = screenRecorder?.StopAsync();
            if (useScrcpy)
            {
                scrcpyEmbedder.Dispose();
            }
            udidScreenControl.Remove(udid);
            webview2.Remove(udid);

            // Stop runwda process if running for this device
            if (OSType.Equals("iOS"))
            {
                try
                {
                    iOSAsyncMethods.GetInstance().StopRunWDAProcess(udid);
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, "Failed to stop RunWDA process during form closing");
                }
            }

            //Hide();
            //try
            //{
            //    bool isItValidSession = AppiumServerSetup.isExpectedDataAvailableInSessionDetails(screenPort.ToString());
            //    if (!isItValidSession)
            //    {
            //        AndroidAPIMethods.DeleteSession(proxyPort, OpenDevice.deviceSessionId[udid]);
            OpenDevice.deviceSessionId.Remove(udid);
            //        AndroidMethods.GetInstance().StopAndroidProxyServer(udid, proxyPort);
            //        AndroidMethods.GetInstance().StopAndroidProxyServer(udid, screenPort);
            //        AndroidMethods.GetInstance().StopUIAutomator(udid);
            //    }
            //}
            //catch (Exception)
            //{
            //}
            //AndroidMethods.GetInstance().StopAndroidProxyServer(udid, proxyPort);
            //AndroidMethods.GetInstance().StopAndroidProxyServer(udid, screenPort);
            //Close();
            //Task.Run(() =>
            //{
            //    try
            //    {
            //        //Common.KillProcessByPortNumber(proxyPort);
            //        //Common.KillProcessByPortNumber(screenPort);
            //        if (OSType.Equals("iOS"))
            //        {
            //            // if we kill, then it will create issue when automation running..
            //            //Common.KillProcessById(iOSAsyncMethods.PortProcessId[proxyPort]);
            //            //Common.KillProcessById(iOSAsyncMethods.PortProcessId[screenPort]);
            //        }
            //        else
            //        {
            //            //AndroidAPIMethods.DeleteSession(proxyPort);
            //            //Common.KillProcessById(AndroidMethods.PortProcessId[proxyPort]);
            //            //Common.KillProcessById(AndroidMethods.PortProcessId[screenPort]);
            //            //AndroidMethods.PortProcessId.Remove(proxyPort);
            //            //AndroidMethods.PortProcessId.Remove(screenPort);  
            //        }
            //    }
            //    catch (Exception)
            //    {
            //    }

            //});
            //foreach (Process proc in Process.GetProcessesByName("msedgewebview2"))
            //{
            //    try
            //    {
            //        if (proc.MainWindowHandle == ScreenWebView.Handle)
            //        {
            //            proc.Kill();
            //        }
            //    }
            //    catch (Exception ex)
            //    {
            //        // Handle exception
            //    }
            //}
            //foreach (Process proc in Process.GetProcessesByName("msedge"))
            //{
            //    try
            //    {
            //        if (proc.MainWindowHandle == ScreenWebView.Handle)
            //        {
            //            proc.Kill();
            //        }
            //    }
            //    catch (Exception ex)
            //    {
            //        // Handle exception
            //    }
            //}
            //foreach (Process proc in Process.GetProcessesByName("adb"))
            //{
            //    try
            //    {
            //        if (proc.MainWindowHandle == ScreenWebView.Handle)
            //        {
            //            proc.Kill();
            //        }
            //    }
            //    catch (Exception ex)
            //    {
            //        // Handle exception
            //    }
            //}
        }

        private async void ScreenControl_FormClosed(object sender, FormClosedEventArgs e)
        {
            //AndroidAPIMethods.DeleteSession(proxyPort, OpenDevice.deviceSessionId[udid]);
            //OpenDevice.deviceSessionId.Remove(udid);
            //AndroidMethods.GetInstance().StopAndroidProxyServer(udid, proxyPort);
            //AndroidMethods.GetInstance().StopAndroidProxyServer(udid, screenPort);
            if (ScreenWebView != null)
            {
                ScreenWebView.Dispose();
            }
            await Task.Run(() =>
            {
                try
                {
                    if (MainScreen.udidProxyPort.ContainsKey(udid))
                    {
                        Common.KillProcessByPortNumber(MainScreen.udidProxyPort[udid]);
                        MainScreen.udidProxyPort.Remove(udid);
                    }
                    if (MainScreen.udidScreenPort.ContainsKey(udid))
                    {
                        Common.KillProcessByPortNumber(MainScreen.udidScreenPort[udid]);
                        MainScreen.udidScreenPort.Remove(udid);
                    }
                }
                catch (Exception)
                {
                }
            });

            GoogleAnalytics.SendEvent("ScreenControl_FormClosed");
        }

        private void ScreenControl_Shown(object sender, EventArgs e)
        {
            string OS = OSType + " " + OSVersion;
            GoogleAnalytics.SendEvent(MethodBase.GetCurrentMethod().Name, OS);
        }

        public async void DrawRectangle(ScreenControl screenControl, int x, int y, int width, int height)
        {
            try
            {
                // Check if drawing is enabled for this instance
                if (!screenControl.ShowExecutionDrawing)
                {
                    return;
                }

                if (useScrcpy)
                {
                    DrawRectangleOnScrcpy(x, y, width, height);
                    // Non-blocking delay - clear drawing after a short time without blocking execution
                    _ = Task.Run(async () =>
                    {
                        await Task.Delay(1000);
                        ClearDrawing();
                    });
                }
                else
                {
                    BeginInvoke(new Action(() =>
                    {
                        screenControl.ScreenWebView.ExecuteScriptAsync($"drawRectangle({x}, {y}, {width}, {height}, {lineWidth}, '{color}', true)");
                        //screenControl.ScreenWebView.ExecuteScriptAsync("drawRectangle(0, 0, 0, 0, 0, '', true)");
                    }));
                }
            }
            catch (Exception)
            {
            }
        }


        public async void DrawArrow(ScreenControl screenControl, int startX, int startY, int endX, int endY)
        {
            try
            {
                // Check if drawing is enabled for this instance
                if (!screenControl.ShowExecutionDrawing)
                {
                    return;
                }

                if (useScrcpy)
                {
                    DrawArrowOnScrcpy(startX, startY, endX, endY, 10);
                    // Non-blocking delay - clear drawing after a short time without blocking execution
                    _ = Task.Run(async () =>
                    {
                        await Task.Delay(1000);
                        ClearDrawing();
                    });
                }
                else
                {
                    BeginInvoke(new Action(() =>
                    {
                        screenControl.ScreenWebView.ExecuteScriptAsync($"drawArrow({startX}, {startY}, {endX}, {endY}, 10, '{color}', true)");
                    }));
                }
            }
            catch (Exception)
            {
            }
        }

        public async void DrawDot(ScreenControl screenControl, int x, int y)
        {
            try
            {
                // Check if drawing is enabled for this instance
                if (!screenControl.ShowExecutionDrawing)
                {
                    return;
                }

                if (useScrcpy)
                {
                    DrawDotOnScrcpy(x, y, 5);
                    // Non-blocking delay - clear drawing after a short time without blocking execution
                    _ = Task.Run(async () =>
                    {
                        await Task.Delay(500);
                        ClearDrawing();
                    });
                }
                else
                {
                    BeginInvoke(new Action(() =>
                    {
                        screenControl.ScreenWebView.ExecuteScriptAsync($"drawDot({x}, {y}, 5, 'red', true)");
                        //screenControl.ScreenWebView.ExecuteScriptAsync($"drawDot(0, 0, 0, '',true)");
                    }));
                }
            }
            catch (Exception)
            {
            }
        }

        static bool isMessageDisplayed = false;
        private async void Screenshot_Click(object sender, EventArgs e)
        {
            string downloadPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            string timestamp = DateTime.Now.ToString("dd-MMM-yyyy_hh.mmtt");
            string filePath = Path.Combine(downloadPath, $"Screenshot_{deviceName}_{timestamp}.png");
            if (OSType.Equals("Android"))
            {
                try
                {
                    await Task.Run(() =>
                    {
                        AndroidMethods.GetInstance().TakeScreenshot(udid, filePath);
                    });
                }
                catch (Exception)
                {
                    MessageBox.Show("Failed to Take Screenshot", "Take Screenshot", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                GoogleAnalytics.SendEvent("Android_TakeScreenshot_ScreenControl");
            }
            else
            {
                try
                {
                    await Task.Run(() =>
                    {
                        iOSMethods.GetInstance().TakeScreenshot(udid, filePath);
                    });
                }
                catch (Exception)
                {
                    MessageBox.Show("Failed to Take Screenshot", "Take Screenshot", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                GoogleAnalytics.SendEvent("iOS_TakeScreenshot_ScreenControl");
            }
            if (MainScreen.ScreenshotNotification)
            {
                Common.ShowNotification("Take Screenshot", "Screenshot saved in Downloads folder.");
            }
            //if (!isMessageDisplayed)
            //{
            //    isMessageDisplayed = true;
            //    MessageBox.Show("Screenshot saved in Downloads folder.\nThis is a one time message for an application lifecycle.", "Take Screenshot", MessageBoxButtons.OK, MessageBoxIcon.Information);
            //}
        }

        private async void SettingsToolStripButton_Click(object sender, EventArgs e)
        {
            await Task.Run(() =>
            {
                if (OSType.Equals("Android"))
                {
                    AndroidMethods.GetInstance().LaunchSettings(udid);
                    GoogleAnalytics.SendEvent("Android_SettingsToolStripButton_Click");
                }
                else
                {
                    string url = "http://localhost:" + proxyPort;
                    iOSAPIMethods.LaunchApp(url, sessionId, "com.apple.Preferences");
                    GoogleAnalytics.SendEvent("iOS_SettingsToolStripButton_Click");
                }
            });
        }

        private void UnlockScreen_Click(object sender, EventArgs e)
        {
            EnterPassword enterPassword = new EnterPassword(OSType, udid, deviceName);
            enterPassword.ShowDialog();
            GoogleAnalytics.SendEvent("UnlockScreen_Click");
        }


        private InstalledAppsList installedAppsListForm;
        private async void manageAppsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                if (installedAppsListForm == null || installedAppsListForm.IsDisposed)
                {
                    installedAppsListForm = new InstalledAppsList(OSType, udid, deviceName);
                    await installedAppsListForm.GetInstalledAppsList(this);
                    installedAppsListForm.Show();
                }
                else
                {
                    if (installedAppsListForm.WindowState == FormWindowState.Minimized)
                    {
                        installedAppsListForm.WindowState = FormWindowState.Normal;
                    }
                    installedAppsListForm.BringToFront();
                }
                GoogleAnalytics.SendEvent("Manage_Apps_Click_ScreenControl");
            }
            catch (Exception exception)
            {
                GoogleAnalytics.SendExceptionEvent("Manage_Apps_Click_ScreenControl", exception.Message);
            }
        }

        private void inspectorToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                ProcessStartInfo psInfo = new ProcessStartInfo
                {
                    FileName = "https://inspector.appiumpro.com/",
                    UseShellExecute = true
                };
                Process.Start(psInfo);
                GoogleAnalytics.SendEvent("ObjectSpy_Click");
            }
            catch (Exception exception)
            {
                GoogleAnalytics.SendExceptionEvent("ObjectSpy_Click", exception.Message);
            }
        }

        private void objectSpyButton_Click(object sender, EventArgs e)
        {
            Object_Spy object_Spy = new Object_Spy(OSType, proxyPort, width, height, sessionId, deviceName, udid);
            object_Spy.Show();
        }

        private async void recentAppsToolStripButton_Click(object sender, EventArgs e)
        {
            try
            {
                await Task.Run(() =>
                {
                    if (isAndroid)
                    {
                        AndroidMethods.GetInstance().ShowRecentApps(udid);
                    }
                    else
                    {
                        int startX = width / 2, startY = height; int endX = startX, endY = (int)(height - (height * 0.1)); ;
                        iOSAPIMethods.Swipe(URL, sessionId, startX, startY, endX, endY, 500);
                    }
                });
                GoogleAnalytics.SendEvent("recentAppsToolStripButton_Click", OSType);
            }
            catch (Exception exception)
            {
                GoogleAnalytics.SendExceptionEvent("recentAppsToolStripButton_Click", exception.Message);
            }
        }

        private void RecordAction(ScreenAction action, DateTime startedAt)
        {
            if (!isRecordingSteps)
            {
                return;
            }
            if (lastRecordedActionTime.HasValue)
            {
                int delay = (int)(startedAt - lastRecordedActionTime.Value).TotalMilliseconds;
                if (delay >= MinRecordedDelayMs)
                {
                    action.DelayBefore = delay;
                }
            }
            recordedActions.Add(action);
            lastRecordedActionTime = DateTime.Now;
        }

        private void SaveRecordedStepsToJson(string filePath)
        {
            try
            {
                // Transform the recorded actions into the desired format
                var formattedActions = recordedActions.SelectMany(action =>
                {
                    var items = new List<Dictionary<string, object>>();
                    if (action.DelayBefore > 0)
                    {
                        items.Add(new Dictionary<string, object>
                        {
                            { "Item1", "Sleep" },
                            { "Item2", new Dictionary<string, object> { { "Duration (ms)", action.DelayBefore } } }
                        });
                    }

                    var item = new Dictionary<string, object>();

                    switch (action.ActionType)
                    {
                        case "Set Device":
                            item["Item1"] = "Set Device";
                            item["Item2"] = new Dictionary<string, object>
                                    {
                                        { "Device Name", deviceName }
                                    };
                            break;

                        case "Click on coordinates":
                            item["Item1"] = "Click on coordinates";
                            item["Item2"] = new Dictionary<string, object>
                                            {
                                                { "X", action.X},
                                                { "Y", action.Y}
                                            };
                            break;

                        case "Long press on coordinates":
                            item["Item1"] = action.ActionType;
                            item["Item2"] = new Dictionary<string, object>
                                            {
                                                { "X", action.X},
                                                { "Y", action.Y}
                                            };
                            break;

                        case "Swipe on coordinates":
                        case "Drag and drop on coordinates":
                            item["Item1"] = action.ActionType;
                            item["Item2"] = new Dictionary<string, object>
                                            {
                                                { "X", action.X},
                                                { "Y", action.Y},
                                                { "End X", action.EndX},
                                                { "End Y", action.EndY}
                                            };
                            break;

                        case "Send Text Without Element":
                            item["Item1"] = "Send Text Without Element";
                            item["Item2"] = new Dictionary<string, object>
                                            {
                                                { "Text to Enter", action.Text }
                                            };
                            break;
                        case "Home":
                            item["Item1"] = "Device Action";
                            item["Item2"] = new Dictionary<string, object>
                                            {
                                                { "Action", "Home" }
                                            };
                            break;
                        case "Back":
                            item["Item1"] = "Device Action";
                            item["Item2"] = new Dictionary<string, object>
                                            {
                                                { "Action", "Back" }
                                            };
                            break;

                        default:
                            item["Item1"] = "Unknown Action";
                            item["Item2"] = new Dictionary<string, object>();
                            break;
                    }

                    items.Add(item);
                    return items;
                }).ToList();

                // Serialize the formatted actions to JSON
                string json = JsonSerializer.Serialize(formattedActions, new JsonSerializerOptions { WriteIndented = true });

                // Save the JSON to a file
                //string timestamp = DateTime.Now.ToString("dd-MMM-yyyy_hh.mm.ss_tt");
                //string filePath = Path.Combine(scriptPath, $"StepsRecorder_{deviceName}_{timestamp}.json");
                File.WriteAllText(filePath, json);

                MessageBox.Show($"Steps saved to {filePath}", "Save Steps", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to save steps: {ex.Message}", "Save Steps Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        bool isPlaying; bool stopExecution;
        private async void playStepsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (isRecordingSteps)
            {
                MessageBox.Show("Recording is in progress. Please stop the recording and then play.", "Play Steps", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            if (recordedActions.Count <= 1)
            {
                MessageBox.Show("No steps recorded to play.", "Play Steps", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (isPlaying)
            {
                stopExecution = true;
                return;
            }
            if (await RunPlayback(playStepsToolStripMenuItem, ExecuteRecordedActions))
            {
                MessageBox.Show("Steps playback completed.", "Play Steps", MessageBoxButtons.OK, MessageBoxIcon.Information);
                GoogleAnalytics.SendEvent("Steps playback completed", OSType);
            }
        }

        private async void playStepsWithRepetitionsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (isRecordingSteps)
            {
                MessageBox.Show("Recording is in progress. Please stop the recording and then play.", "Play Steps", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            if (recordedActions.Count <= 1)
            {
                MessageBox.Show("No steps recorded to play.", "Play Steps", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (isPlaying)
            {
                stopExecution = true;
                return;
            }

            // Prompt user for number of repetitions using InputBox
            string input = Interaction.InputBox("Enter the number of times to repeat the steps:", "Play Steps - Repetitions", "1");

            if (string.IsNullOrWhiteSpace(input))
            {
                return; // User cancelled
            }

            if (!int.TryParse(input, out int repetitions) || repetitions <= 0)
            {
                MessageBox.Show("Please enter a valid positive number.", "Invalid Input", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            bool completed = await RunPlayback(playStepsWithRepetitionsToolStripMenuItem, () =>
            {
                for (int i = 0; i < repetitions; i++)
                {
                    if (stopExecution)
                    {
                        repetitions = i;
                        break;
                    }
                    ExecuteRecordedActions();
                }
            });
            if (completed)
            {
                MessageBox.Show($"Steps playback completed ({repetitions} repetition(s)).", "Play Steps", MessageBoxButtons.OK, MessageBoxIcon.Information);
                GoogleAnalytics.SendEvent($"Steps playback completed with {repetitions} repetitions", OSType);
            }
        }

        private async void playStepsWithDurationToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (isRecordingSteps)
            {
                MessageBox.Show("Recording is in progress. Please stop the recording and then play.", "Play Steps", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            if (recordedActions.Count <= 1)
            {
                MessageBox.Show("No steps recorded to play.", "Play Steps", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (isPlaying)
            {
                stopExecution = true;
                return;
            }

            // Prompt user for duration in seconds using InputBox
            string input = Interaction.InputBox("Enter the duration in seconds to repeat the steps:", "Play Steps - Duration", "60");

            if (string.IsNullOrWhiteSpace(input))
            {
                return; // User cancelled
            }

            if (!int.TryParse(input, out int durationSeconds) || durationSeconds <= 0)
            {
                MessageBox.Show("Please enter a valid positive number of seconds.", "Invalid Input", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            int executionCount = 0;
            bool completed = await RunPlayback(playStepsWithDurationToolStripMenuItem, () =>
            {
                var endTime = DateTime.Now.AddSeconds(durationSeconds);

                while (DateTime.Now < endTime)
                {
                    if (stopExecution)
                    {
                        break;
                    }
                    ExecuteRecordedActions();
                    executionCount++;
                }
            });
            if (completed)
            {
                MessageBox.Show($"Steps playback completed ({executionCount} execution(s) in {durationSeconds} seconds).", "Play Steps", MessageBoxButtons.OK, MessageBoxIcon.Information);
                GoogleAnalytics.SendEvent($"Steps playback completed with {durationSeconds}s duration", OSType);
            }
        }

        // Runs the playback with the chosen menu item acting as the Stop button, and always restores the menu.
        // Returns false if a step failed or the window was closed, so no completion message should be shown.
        private async Task<bool> RunPlayback(ToolStripMenuItem activeItem, Action playback)
        {
            var playItems = new[] { playStepsToolStripMenuItem, playStepsWithRepetitionsToolStripMenuItem, playStepsWithDurationToolStripMenuItem };
            string idleText = activeItem.Text;
            foreach (var item in playItems)
            {
                item.Enabled = item == activeItem;
            }
            activeItem.Image = Resources.stop_button;
            activeItem.Text = "Stop execution";
            isPlaying = true;
            try
            {
                await Task.Run(playback);
                return !IsDisposed;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Steps playback failed");
                if (!IsDisposed)
                {
                    MessageBox.Show(ex.Message, "Play Steps", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                return false;
            }
            finally
            {
                isPlaying = false;
                stopExecution = false;
                foreach (var item in playItems)
                {
                    item.Enabled = true;
                }
                activeItem.Image = Resources.play;
                activeItem.Text = idleText;
            }
        }

        private void ExecuteRecordedActions()
        {
            // Index 0 is the "Set Device" entry, so the index matches the step number.
            for (int step = 0; step < recordedActions.Count; step++)
            {
                var action = recordedActions[step];
                WaitUnlessStopped(action.DelayBefore);
                if (stopExecution)
                {
                    break;
                }
                try
                {
                    ExecuteRecordedAction(action);
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException($"Step {step} ({action.ActionType}) failed: {ex.Message}", ex);
                }
            }
        }

        private void WaitUnlessStopped(int milliseconds)
        {
            var timer = Stopwatch.StartNew();
            while (!stopExecution && timer.ElapsedMilliseconds < milliseconds)
            {
                Thread.Sleep((int)Math.Min(100, Math.Max(1, milliseconds - timer.ElapsedMilliseconds)));
            }
        }

        // The device methods mostly swallow their errors, so check the connection and responses here.
        private void ExecuteRecordedAction(ScreenAction action)
        {
            if (action.ActionType == "Set Device")
            {
                return;
            }
            if (connectionLost || sessionId == "nosession")
            {
                throw new InvalidOperationException("The connection to the device is lost.");
            }

            switch (action.ActionType)
            {
                case "Click on coordinates":
                    if (isAndroid)
                    {
                        AndroidMethods.GetInstance().Tap(udid, action.X, action.Y);
                    }
                    else
                    {
                        EnsureSucceeded(iOSAPIMethods.Tap(URL, sessionId, action.X, action.Y));
                    }
                    break;

                case "Long press on coordinates":
                    if (isAndroid)
                    {
                        AndroidMethods.GetInstance().LongPress(udid, action.X, action.Y);
                    }
                    else
                    {
                        EnsureSucceeded(iOSAPIMethods.LongPress(URL, sessionId, action.X, action.Y));
                    }
                    break;

                case "Swipe on coordinates":
                    if (isAndroid)
                    {
                        AndroidMethods.GetInstance().SwipeForScreenControl(udid, action.X, action.Y, action.EndX, action.EndY, 300);
                    }
                    else
                    {
                        iOSAPIMethods.Swipe(URL, sessionId, action.X, action.Y, action.EndX, action.EndY, 300);
                    }
                    break;

                case "Drag and drop on coordinates":
                    if (isAndroid)
                    {
                        AndroidAPIMethods.DragDrop(udid, sessionId, proxyPort, action.X, action.Y, action.EndX, action.EndY).GetAwaiter().GetResult();
                    }
                    else
                    {
                        iOSAPIMethods.DragDrop(URL, sessionId, action.X, action.Y, action.EndX, action.EndY);
                    }
                    break;

                case "Send Text Without Element":
                    if (isAndroid)
                    {
                        AndroidMethods.GetInstance().SendText(udid, action.Text);
                    }
                    else
                    {
                        EnsureSucceeded(iOSAPIMethods.SendText(URL, sessionId, action.Text));
                    }
                    break;

                case "Home":
                    if (isAndroid)
                    {
                        AndroidMethods.GetInstance().GoToHome(udid);
                    }
                    else
                    {
                        iOSAPIMethods.GoToHome(proxyPort);
                    }
                    break;

                case "Back":
                    if (isAndroid)
                    {
                        AndroidMethods.GetInstance().Back(udid);
                    }
                    break;
            }
        }

        private static void EnsureSucceeded(string status)
        {
            if (status != "OK")
            {
                throw new InvalidOperationException("The device did not accept the command (" + (string.IsNullOrEmpty(status) ? "no response" : status) + ").");
            }
        }

        private void RecordAndStopRecordingSteps_ButtonClick(object sender, EventArgs e)
        {
            if (useScrcpy && isAndroid)
            {
                MessageBox.Show("Record and playback feature supported only with UiAutomator2 screen mirroring for now.\n\nClose this screen mirroring window. Go to Settings -> Android Screen Mirroring -> Use UiAutomator2 -> Open device -> Try Recording again.", "", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            if (isPlaying)
            {
                MessageBox.Show("Playback is in progress. Please stop the playback and then record.", "Record Steps", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            isRecordingSteps = !isRecordingSteps;
            if (isRecordingSteps)
            {
                RecordAndStopRecordingSteps.Image = Resources.RecordStepsGif;
                recordedActions.Clear();
                lastRecordedActionTime = null;
                recordedActions.Add(new ScreenAction
                {
                    ActionType = "Set Device",
                });
                MessageBox.Show("Recording steps started.", "Record Steps", MessageBoxButtons.OK, MessageBoxIcon.Information);
                GoogleAnalytics.SendEvent("Recording steps started", OSType);
            }
            else
            {
                RecordAndStopRecordingSteps.Image = Resources.RecordSteps;
                if (recordedActions.Count <= 1)
                {
                    MessageBox.Show("Recording steps have stopped. But no actions performed on the screen. So, nothing to save or play.", "Record Steps", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                var result = MessageBox.Show("Recording steps have stopped. You can press the play steps button to execute the recorded steps any number of times until you close this screen. If you want to execute it in the future(with Tools->Test Runner), you can save it.\n\nDo you want to save the script ? ", "Record Steps", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                GoogleAnalytics.SendEvent("Recording steps stopped", OSType);
                if (result == DialogResult.Yes)
                {
                    using (SaveFileDialog saveFileDialog = new SaveFileDialog())
                    {
                        saveFileDialog.Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*";
                        saveFileDialog.Title = "Save Recorded Steps";
                        saveFileDialog.DefaultExt = "json";
                        saveFileDialog.AddExtension = true;
                        string timestamp = DateTime.Now.ToString("dd-MMM-yyyy_hh.mm.ss_tt");
                        saveFileDialog.FileName = $"StepsRecorder_{deviceName}_{timestamp}.json";

                        if (saveFileDialog.ShowDialog() == DialogResult.OK)
                        {
                            // Call the method to save recorded steps and pass the selected file path
                            SaveRecordedStepsToJson(saveFileDialog.FileName);
                            GoogleAnalytics.SendEvent("Recording steps saved in file", OSType);
                        }
                    }
                }
            }
        }

        private void readMeToolStripMenuItem_Click(object sender, EventArgs e)
        {
            string message = @"Record and Playback Feature:

                                - This feature allows you to capture your interactions with the mobile device and replay them later.
                                
                                - You can play the recorded steps by clicking Play steps, until this window closed.                                

                                - You can save the steps as a script and use them later in the Test Runner feature which is available under Tools.

                                - It's ideal for automating repetitive tasks and testing workflows efficiently.";

            MessageBox.Show(message, "Record and Playback - Read Me", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void copyProxyPortToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Clipboard.SetText(proxyPort.ToString());
            ToastMessage.Display(this, "Proxy port copied to clipboard");
        }

        private void copyScreenPortToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Clipboard.SetText(screenPort.ToString());
            ToastMessage.Display(this, "Screen port copied to clipboard");
        }

        private void copySessionIDToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Clipboard.SetText(sessionId);
            ToastMessage.Display(this, "Session ID copied to clipboard");
        }

        private void copySessionURLToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Clipboard.SetText(sessionURL);
            ToastMessage.Display(this, "Session URL copied to clipboard");
        }

        private void copySerialNumberToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Clipboard.SetText(deviceSerialNumber);
            ToastMessage.Display(this, "Serial number copied to clipboard");
        }

        private void copyModelNumberToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Clipboard.SetText(deviceModel);
            ToastMessage.Display(this, "Model number copied to clipboard");
        }

        private void copyOSVersionToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Clipboard.SetText(OSType + " " + OSVersion);
            ToastMessage.Display(this, "OS version copied to clipboard");
        }

        private void copyAllInfoToolStripMenuItem_Click(object sender, EventArgs e)
        {
            string deviceName = "Device Name - " + this.deviceName;
            string deviceOS = "Device OS - " + OSType;
            string deviceOSVersion = "OS Version - " + OSVersion;
            string deviceModel = "Model - " + this.deviceModel;
            string deviceSerialNumber = "Serial Number - " + this.deviceSerialNumber;
            string udid = "UDID - " + this.udid;
            string deviceDetails = deviceName + "\n" + deviceOS + "\n" + deviceOSVersion + "\n" + deviceModel + "\n" + deviceSerialNumber + "\n" + udid;
            Clipboard.SetText(deviceDetails);
            ToastMessage.Display(this, "Device details copied to clipboard");
        }

        private void copyUDIDToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Clipboard.SetText(this.udid);
            ToastMessage.Display(this, "UDID copied to clipboard");
        }

        private void ScreenWebView_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Back)
            {
                if (OSType.Equals("iOS"))
                {
                    iOSAPIMethods.BackSpace(URL, sessionId);
                }
                else
                {
                    AndroidMethods.GetInstance().BackSpace(udid);
                }
            }
            else if (e.KeyCode == Keys.Delete)
            {
                if (OSType.Equals("Android"))
                {
                    AndroidMethods.GetInstance().Delete(udid);
                }
                //iOS don't have delete option
            }
            else if (e.KeyCode == Keys.Up)
            {
                if (OSType.Equals("Android"))
                {
                    AndroidMethods.GetInstance().UpArrow(udid);
                }
            }
            else if (e.KeyCode == Keys.Down)
            {
                if (OSType.Equals("Android"))
                {
                    AndroidMethods.GetInstance().DownArrow(udid);
                }
            }
            else if (e.KeyCode == Keys.Left)
            {
                if (OSType.Equals("Android"))
                {
                    AndroidMethods.GetInstance().LeftArrow(udid);
                }
            }
            else if (e.KeyCode == Keys.Right)
            {
                if (OSType.Equals("Android"))
                {
                    AndroidMethods.GetInstance().RightArrow(udid);
                }
            }
        }

        private void ScreenWebView_PreviewKeyDown(object sender, PreviewKeyDownEventArgs e)
        {
            Debug.WriteLine($"PreviewKeyDown: {e.KeyCode}");
            if (e.KeyCode == Keys.Back || e.KeyCode == Keys.Delete ||
                e.KeyCode == Keys.Up || e.KeyCode == Keys.Down ||
                e.KeyCode == Keys.Left || e.KeyCode == Keys.Right)
            {
                e.IsInputKey = true;
            }
        }

        private void showDeviceInfoToolStripMenuItem_Click(object sender, EventArgs e)
        {
            string deviceName = "Device Name - " + this.deviceName;
            string deviceOS = "Device OS - " + OSType;
            string deviceOSVersion = "OS Version - " + OSVersion;
            string deviceModel = "Model - " + this.deviceModel;
            string deviceSerialNumber = "Serial Number - " + this.deviceSerialNumber;
            string udid = "UDID - " + this.udid;
            string deviceDetails = deviceName + "\n" + deviceOS + "\n" + deviceOSVersion + "\n" + deviceModel + "\n" + deviceSerialNumber + "\n" + udid;
            MessageBox.Show(deviceDetails, "Device Info - " + this.deviceName, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        //<<<------------------------------------------scrcpy embedding methods------------------------------------------>>>
        private ScrcpyEmbedder scrcpyEmbedder;
        private OverlayForm scrcpyOverlayForm;
        private async Task InitializeScrcpy()
        {
            try
            {
                Logger.Info("Initializing scrcpy for Android device...");

                // Create scrcpy embedder
                scrcpyEmbedder = new ScrcpyEmbedder(FilesPath.scrcpy);

                // Create the form but don't show it yet
                this.CreateHandle(); // Force handle creation without showing

                // Configure the host panel
                int topOffset = 0;
                int bottomOffset = 0;

                // Position the panel in the available client area
                scrcpyEmbedder.HostPanel.Location = new Point(0, topOffset);
                scrcpyEmbedder.HostPanel.Size = new Size(width, height - bottomOffset);
                scrcpyEmbedder.HostPanel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
                scrcpyEmbedder.HostPanel.BackColor = Color.Black;

                // Add to form
                this.Controls.Add(scrcpyEmbedder.HostPanel);

                // Force panel handle creation
                var panelHandle = scrcpyEmbedder.HostPanel.Handle;

                // Add event handlers
                scrcpyEmbedder.HostPanel.MouseDown += WebView_MouseDown;
                scrcpyEmbedder.HostPanel.MouseUp += WebView_MouseUp;
                scrcpyEmbedder.HostPanel.MouseMove += GetMouseCoordinate;

                // Create and show the overlay (top-level window) to avoid flicker
                CreateAndShowOverlay();
                // Position overlay to cover the scrcpy panel
                UpdateOverlayBounds();
                // Initialize overlay with a blank rectangle (none yet)
                scrcpyOverlayForm?.SetRectangle(null);

                // Ensure proper Z-order
                scrcpyEmbedder.HostPanel.BringToFront();

                // Now start scrcpy (this happens hidden)
                bool scrcpyStarted = await scrcpyEmbedder.StartAsync(udid);
                if (!scrcpyStarted)
                {
                    Logger.Error("Failed to start scrcpy");
                    this.Show(); // Show form even on error
                    MessageBox.Show("Failed to start screen mirroring. Go to Menu->Settings->Android Screen Mirroring->Use UiAutomator2", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                // small delay to stabilize
                await Task.Delay(1000);

                screenControlButtons(true);
                Logger.Info("Scrcpy started successfully");

                // NOW show the form after everything is ready
                this.Show();
                this.Activate();
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Error initializing scrcpy");
                this.Show(); // Show form even on error
                MessageBox.Show($"Error starting screen mirroring: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void CreateAndShowOverlay()
        {
            if (scrcpyOverlayForm == null || scrcpyOverlayForm.IsDisposed)
            {
                scrcpyOverlayForm = new OverlayForm
                {
                    LineColor = Color.Red,
                    LineWidth = 2,
                    DebugVisible = false  // <-- CHANGE THIS TO FALSE!
                };

                // Synchronize TopMost state with parent form
                scrcpyOverlayForm.TopMost = this.TopMost;


                // Position BEFORE showing
                AttachOverlayPositioning();
                UpdateOverlayBounds();

                // Now show
                scrcpyOverlayForm.Show(this);
                scrcpyOverlayForm.BringToFront();
            }
        }

        private void UpdateOverlayBounds()
        {
            if (scrcpyOverlayForm == null || scrcpyOverlayForm.IsDisposed) return;

            var panelScreenPos = scrcpyEmbedder.HostPanel.PointToScreen(Point.Empty);
            scrcpyOverlayForm.Bounds = new Rectangle(panelScreenPos, scrcpyEmbedder.HostPanel.Size);
            scrcpyOverlayForm.BringToFront();
        }

        private void AttachOverlayPositioning()
        {
            if (scrcpyEmbedder != null && scrcpyEmbedder.HostPanel != null)
            {
                scrcpyEmbedder.HostPanel.SizeChanged += (s, e) => UpdateOverlayBounds();
                scrcpyEmbedder.HostPanel.LocationChanged += (s, e) => UpdateOverlayBounds();
            }
            this.Move += (s, e) => UpdateOverlayBounds();
            this.Resize += (s, e) => UpdateOverlayBounds();
        }

        private Color GetCurrentColor()
        {
            try
            {
                // This handles both hex codes (#FF0000) and named colors (Red)
                return ColorTranslator.FromHtml(color);
            }
            catch
            {
                // If conversion fails, use pure red
                return Color.FromArgb(255, 0, 0); // Pure red: R=255, G=0, B=0
            }
        }

        public void DrawRectangleOnScrcpy(int x, int y, int w, int h)
        {
            if (scrcpyOverlayForm == null || scrcpyOverlayForm.IsDisposed)
                return;

            var rect = new Rectangle(x, y, w, h);
            var drawColor = GetCurrentColor(); // Use same color as WebView2
            if (scrcpyOverlayForm.InvokeRequired)
            {
                scrcpyOverlayForm.BeginInvoke(new Action(() =>
                {
                    scrcpyOverlayForm.LineColor = drawColor;      // Same color as WebView2
                    scrcpyOverlayForm.LineWidth = lineWidth;      // Same lineWidth as WebView2 (should be 2)
                    scrcpyOverlayForm.SetRectangle(rect);
                }));
            }
            else
            {
                scrcpyOverlayForm.LineColor = drawColor;
                scrcpyOverlayForm.LineWidth = lineWidth;
                scrcpyOverlayForm.SetRectangle(rect);
            }
        }

        // Update DrawDotOnScrcpy to use the color field
        public void DrawDotOnScrcpy(int x, int y, int radius = 5)
        {
            if (scrcpyOverlayForm == null || scrcpyOverlayForm.IsDisposed)
                return;

            var point = new Point(x, y);
            var drawColor = GetCurrentColor(); // Use the same color as WebView2

            if (scrcpyOverlayForm.InvokeRequired)
            {
                scrcpyOverlayForm.BeginInvoke(new Action(() =>
                {
                    scrcpyOverlayForm.LineColor = drawColor;
                    scrcpyOverlayForm.SetDot(point, radius);
                }));
            }
            else
            {
                scrcpyOverlayForm.LineColor = drawColor;
                scrcpyOverlayForm.SetDot(point, radius);
            }
        }

        // Update DrawArrowOnScrcpy to use the color field
        public void DrawArrowOnScrcpy(int startX, int startY, int endX, int endY, int arrowHeadSize = 10)
        {
            if (scrcpyOverlayForm == null || scrcpyOverlayForm.IsDisposed)
                return;

            var drawColor = GetCurrentColor(); // Use the same color as WebView2

            if (scrcpyOverlayForm.InvokeRequired)
            {
                scrcpyOverlayForm.BeginInvoke(new Action(() =>
                {
                    scrcpyOverlayForm.LineColor = drawColor;
                    scrcpyOverlayForm.LineWidth = lineWidth; // Use the lineWidth field
                    scrcpyOverlayForm.SetArrow(startX, startY, endX, endY, arrowHeadSize);
                }));
            }
            else
            {
                scrcpyOverlayForm.LineColor = drawColor;
                scrcpyOverlayForm.LineWidth = lineWidth;
                scrcpyOverlayForm.SetArrow(startX, startY, endX, endY, arrowHeadSize);
            }
        }

        public void ClearDrawing()
        {
            if (scrcpyOverlayForm == null || scrcpyOverlayForm.IsDisposed)
                return;

            if (scrcpyOverlayForm.InvokeRequired)
            {
                scrcpyOverlayForm.BeginInvoke(new Action(() =>
                {
                    scrcpyOverlayForm.SetRectangle(null);
                }));
            }
            else
            {
                scrcpyOverlayForm.SetRectangle(null);
            }
        }

        private async void backToolStripMenuItem_Click(object sender, EventArgs e)
        {
            RecordAction(new ScreenAction { ActionType = "Back" }, DateTime.Now);
            await Task.Run(() =>
            {
                AndroidMethods.GetInstance().Back(udid);
            });
            GoogleAnalytics.SendEvent("BackButton_Click");
        }

        private async void recentToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                await Task.Run(() =>
                {
                    if (isAndroid)
                    {
                        AndroidMethods.GetInstance().ShowRecentApps(udid);
                    }
                    else
                    {
                        int startX = width / 2, startY = height; int endX = startX, endY = (int)(height - (height * 0.1)); ;
                        iOSAPIMethods.Swipe(URL, sessionId, startX, startY, endX, endY, 500);
                    }
                });
                GoogleAnalytics.SendEvent("recentAppsToolStripButton_Click", OSType);
            }
            catch (Exception exception)
            {
                GoogleAnalytics.SendExceptionEvent("recentAppsToolStripButton_Click", exception.Message);
            }
        }

        private async void navigationHomeSplitButton_ButtonClick(object sender, EventArgs e)
        {
            RecordAction(new ScreenAction { ActionType = "Home" }, DateTime.Now);

            await Task.Run(() =>
            {
                if (OSType.Equals("iOS"))
                {
                    iOSAPIMethods.GoToHome(proxyPort);
                    GoogleAnalytics.SendEvent("HomeButton_Click", "iOS");
                }
                else
                {
                    AndroidMethods.GetInstance().GoToHome(udid);
                    GoogleAnalytics.SendEvent("HomeButton_Click", "Android");
                }
            });
        }

        private ScreenRecorder? screenRecorder;
        private bool isStartingScreenRecording = false;

        private async void recordScreenToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (isStartingScreenRecording)
            {
                return;
            }
            GoogleAnalytics.SendEvent("RecordButton_Click");
            if (screenRecorder != null)
            {
                // ShowRecordingResult resets the button once the file is saved.
                recordScreenToolStripMenuItem.Enabled = false;
                _ = screenRecorder.StopAsync();
                return;
            }

            isStartingScreenRecording = true;
            recordScreenToolStripMenuItem.Image = Resources.record_inprogress;
            try
            {
                screenRecorder = await StartScreenRecorder();
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Failed to start screen recording");
                recordScreenToolStripMenuItem.Image = Resources.record_button;
                MessageBox.Show("Failed to Record Screen.\n\n" + ex.Message, "Record Screen", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            finally
            {
                isStartingScreenRecording = false;
            }

            if (IsDisposed)
            {
                _ = screenRecorder.StopAsync();
            }
            else
            {
                ToastMessage.Display(this, "Screen recording started");
            }
            ShowRecordingResult(screenRecorder);
        }

        private Task<ScreenRecorder> StartScreenRecorder()
        {
            string downloadPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            string safeDeviceName = string.Concat(deviceName.Split(Path.GetInvalidFileNameChars())).Replace("'", "").Replace(" ", "_");
            string timestamp = DateTime.Now.ToString("dd-MMM-yyyy_hh.mm.sstt");
            string outputPath = Path.Combine(downloadPath, $"Screen_Recording_{safeDeviceName}_{timestamp}");
            string ffmpegPath = FilesPath.FFMpegFilePath + "ffmpeg.exe";

            if (isAndroid)
            {
                return Task.Run(() =>
                {
                    string serial = AndroidMethods.GetInstance().EnsureWirelessDeviceConnected(udid);
                    return ScreenRecorder.StartAndroidAsync(FilesPath.scrcpy, ffmpegPath, serial, outputPath);
                });
            }
            return ScreenRecorder.StartMjpegAsync(ffmpegPath, $"http://{IPAddress}:{screenPort}", outputPath);
        }

        // Runs whether the user stopped the recording or it ended by itself (device disconnected, window closed).
        private async void ShowRecordingResult(ScreenRecorder recorder)
        {
            string? savedFile = await recorder.Completion;
            screenRecorder = null;
            if (!IsDisposed)
            {
                recordScreenToolStripMenuItem.Image = Resources.record_button;
                recordScreenToolStripMenuItem.Enabled = true;
            }

            if (savedFile == null)
            {
                MessageBox.Show("Screen recording failed. No video was saved.", "Record Screen", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            else
            {
                // This window may already be closed, in which case the toast goes to the bottom of the screen.
                ToastMessage.Display(IsDisposed ? null : this, "Screen recording saved in Downloads folder");
                if (MainScreen.ScreenRecordingNotification)
                {
                    Common.ShowNotification("Record Screen", "Screen Recording saved in Downloads folder.");
                }
            }
        }

        private async void TakeScreenshotToolStripSplitButton1_ButtonClick(object sender, EventArgs e)
        {
            ToastMessage.Display(this, "Taking screenshot...");
            string downloadPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            string timestamp = DateTime.Now.ToString("dd-MMM-yyyy_hh.mmtt");
            string filePath = Path.Combine(downloadPath, $"Screenshot_{deviceName}_{timestamp}.png");
            if (OSType.Equals("Android"))
            {
                try
                {
                    await Task.Run(() =>
                    {
                        AndroidMethods.GetInstance().TakeScreenshot(udid, filePath);
                    });
                }
                catch (Exception)
                {
                    MessageBox.Show("Failed to Take Screenshot", "Take Screenshot", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                GoogleAnalytics.SendEvent("Android_TakeScreenshot_ScreenControl");
            }
            else
            {
                try
                {
                    await Task.Run(() =>
                    {
                        iOSMethods.GetInstance().TakeScreenshot(udid, filePath);
                    });
                }
                catch (Exception)
                {
                    MessageBox.Show("Failed to Take Screenshot", "Take Screenshot", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                GoogleAnalytics.SendEvent("iOS_TakeScreenshot_ScreenControl");
            }
            // The capture methods don't throw on every failure, so check that the file was really written.
            var screenshot = new FileInfo(filePath);
            bool isSaved = screenshot.Exists && screenshot.Length > 0;
            ToastMessage.Display(IsDisposed ? null : this, isSaved
                ? "Screenshot saved in Downloads folder"
                : "Screenshot could not be saved");
            if (isSaved && MainScreen.ScreenshotNotification)
            {
                Common.ShowNotification("Take Screenshot", "Screenshot saved in Downloads folder.");
            }
            //if (!isMessageDisplayed)
            //{
            //    isMessageDisplayed = true;
            //    MessageBox.Show("Screenshot saved in Downloads folder.\nThis is a one time message for an application lifecycle.", "Take Screenshot", MessageBoxButtons.OK, MessageBoxIcon.Information);
            //}
        }

        private async void launchSettingsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            await Task.Run(() =>
            {
                if (OSType.Equals("Android"))
                {
                    AndroidMethods.GetInstance().LaunchSettings(udid);
                    GoogleAnalytics.SendEvent("Android_SettingsToolStripButton_Click");
                }
                else
                {
                    string url = "http://localhost:" + proxyPort;
                    iOSAPIMethods.LaunchApp(url, sessionId, "com.apple.Preferences");
                    GoogleAnalytics.SendEvent("iOS_SettingsToolStripButton_Click");
                }
            });
        }

        private async void controlCenterToolStripMenuItem_Click(object sender, EventArgs e)
        {
            await Task.Run(() =>
            {
                if (OSType.Equals("iOS"))
                {
                    if (isControlCenterOpen == false)
                    {
                        iOSAPIMethods.OpenControlCenter(URL, sessionId, width, height);
                        //controlCenter.Text = "Close Control Center";
                        isControlCenterOpen = true;
                    }
                    else
                    {
                        iOSAPIMethods.CloseControlCenter(URL, sessionId, width);
                        //controlCenter.Text = "Open Control Center";
                        isControlCenterOpen = false;
                    }
                    GoogleAnalytics.SendEvent("controlCenter_Click", "iOS");
                }
                else
                {
                    if (isControlCenterOpen == false)
                    {
                        AndroidMethods.GetInstance().OpenNotification(udid);
                        //controlCenter.Text = "Close Control Center";
                        isControlCenterOpen = true;
                    }
                    else
                    {
                        AndroidMethods.GetInstance().CloseNotification(udid);
                        //controlCenter.Text = "Open Control Center";
                        isControlCenterOpen = false;
                    }
                    GoogleAnalytics.SendEvent("controlCenter_Click", "Android");
                }
            });
        }

        private void showStatusTextToolStripMenuItem_Click(object sender, EventArgs e)
        {
            // Toggle the status text display setting for this screen control instance
            ShowExecutionStatusText = showStatusTextToolStripMenuItem.Checked;

            // Clear status text if disabled
            if (!ShowExecutionStatusText)
            {
                if (!toolStripStatusLabel.IsDisposed)
                {
                    toolStripStatusLabel.Text = "";
                }
            }
        }

        private void showDrawingToolStripMenuItem_Click(object sender, EventArgs e)
        {
            // Toggle the drawing display setting for this screen control instance
            ShowExecutionDrawing = showDrawingToolStripMenuItem.Checked;

            // Clear any existing drawings if disabled
            if (!ShowExecutionDrawing)
            {
                ClearDrawing();
            }
        }

        private async void viewDeviceLogsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            GoogleAnalytics.SendEvent("viewDeviceLogsToolStripMenuItem_Click_ScreenControl", OSType);
            await Common.ViewDeviceLogs(udid, deviceName, OSType);
        }

        // Tooltip is applied in code so the designer file stays untouched.
        private void SetInspectorToolTip()
        {
            inspectorButton.ToolTipText = Common.InspectorButtonToolTip;
        }

        private async void inspectorButton_ButtonClick(object sender, EventArgs e)
        {
            GoogleAnalytics.SendEvent("appiumInspectorToolStripMenuItem_Click_ScreenControl", OSType);
            await Common.OpenDeviceInInspector(Common.BuildDeviceCapabilities(OSType, OSVersion, udid), udid);
        }

        private void objectSpyToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Object_Spy object_Spy = new Object_Spy(OSType, proxyPort, width, height, sessionId, deviceName, udid);
            object_Spy.Show();
        }

        //<<<------------------------------------------------------------------------------------------------------------>>>
    }

    public class ScreenAction
    {
        public string ActionType { get; set; } // "tap", "swipe", "sendkeys"
        public int X { get; set; }
        public int Y { get; set; }
        public int EndX { get; set; } // For swipe and drag and drop
        public int EndY { get; set; }
        public int DelayBefore { get; set; } // Pause before this action, in milliseconds
        public string Text { get; set; } // For send keys
    }

    public class OverlayForm : Form
    {
        private Rectangle? rectToDraw;
        private Point? dotToDraw;
        private Arrow? arrowToDraw;

        public Color LineColor { get; set; } = Color.Red;
        public int LineWidth { get; set; } = 2;
        public int DotRadius { get; set; } = 5;
        public bool DebugVisible { get; set; } = false;

        public OverlayForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;

            BackColor = Color.Lime;
            TransparencyKey = Color.Lime;

            this.Load += (s, e) => ApplyClickThroughStyles();
        }

        private void ApplyClickThroughStyles()
        {
            const int WS_EX_TRANSPARENT = 0x20;
            const int WS_EX_LAYERED = 0x00080000;

            IntPtr hWnd = this.Handle;
            IntPtr ex = NativeMethods.GetWindowLongPtrFallback(hWnd, NativeMethods.GWL_EXSTYLE);
            long exLong = ex == IntPtr.Zero ? 0 : ex.ToInt64();
            exLong |= (WS_EX_TRANSPARENT | WS_EX_LAYERED);
            NativeMethods.SetWindowLongPtrFallback(hWnd, NativeMethods.GWL_EXSTYLE, new IntPtr(exLong));
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= NativeMethods.WS_EX_TRANSPARENT | NativeMethods.WS_EX_LAYERED;
                return cp;
            }
        }

        public void SetRectangle(Rectangle? r)
        {
            rectToDraw = r;
            dotToDraw = null;
            arrowToDraw = null;
            Invalidate();
            Update();
        }

        public void SetDot(Point? p, int radius = 5)
        {
            dotToDraw = p;
            DotRadius = radius;
            rectToDraw = null;
            arrowToDraw = null;
            Invalidate();
            Update();
        }

        public void SetArrow(int startX, int startY, int endX, int endY, int arrowHeadSize = 10)
        {
            arrowToDraw = new Arrow
            {
                StartX = startX,
                StartY = startY,
                EndX = endX,
                EndY = endY,
                ArrowHeadSize = arrowHeadSize
            };
            rectToDraw = null;
            dotToDraw = null;
            Invalidate();
            Update();
        }

        public void ClearAll()
        {
            rectToDraw = null;
            dotToDraw = null;
            arrowToDraw = null;
            Invalidate();
            Update();
        }


        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);

            e.Graphics.Clear(BackColor);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            // Add these for better rendering
            e.Graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            e.Graphics.CompositingQuality = System.Drawing.Drawing2D.CompositingQuality.HighQuality;

            if (DebugVisible)
            {
                using (var br = new SolidBrush(Color.FromArgb(80, Color.Yellow)))
                {
                    e.Graphics.FillRectangle(br, ClientRectangle);
                }
            }

            // Draw Rectangle
            if (rectToDraw.HasValue)
            {
                var r = rectToDraw.Value;
                r.Intersect(new Rectangle(0, 0, Width, Height));

                if (r.Width > 0 && r.Height > 0)
                {
                    using (var pen = new Pen(LineColor, LineWidth))
                    {
                        // REMOVE Inset alignment - this was causing the darker color!
                        // pen.Alignment = System.Drawing.Drawing2D.PenAlignment.Inset;

                        // Use Center alignment for clearer, brighter color
                        pen.Alignment = System.Drawing.Drawing2D.PenAlignment.Center;
                        e.Graphics.DrawRectangle(pen, r);
                    }
                }
            }

            // Draw Dot
            if (dotToDraw.HasValue)
            {
                var p = dotToDraw.Value;
                if (p.X >= 0 && p.X < Width && p.Y >= 0 && p.Y < Height)
                {
                    using (var brush = new SolidBrush(LineColor))
                    {
                        int diameter = DotRadius * 2;
                        e.Graphics.FillEllipse(brush, p.X - DotRadius, p.Y - DotRadius, diameter, diameter);
                    }
                }
            }

            // Draw Arrow
            if (arrowToDraw.HasValue)
            {
                var arrow = arrowToDraw.Value;
                using (var pen = new Pen(LineColor, LineWidth))
                {
                    pen.Alignment = System.Drawing.Drawing2D.PenAlignment.Center; // Same as rectangle

                    // Draw the main line
                    e.Graphics.DrawLine(pen, arrow.StartX, arrow.StartY, arrow.EndX, arrow.EndY);

                    // Calculate arrow head
                    double angle = Math.Atan2(arrow.EndY - arrow.StartY, arrow.EndX - arrow.StartX);
                    double arrowAngle = Math.PI / 6;

                    int arrowHead1X = (int)(arrow.EndX - arrow.ArrowHeadSize * Math.Cos(angle - arrowAngle));
                    int arrowHead1Y = (int)(arrow.EndY - arrow.ArrowHeadSize * Math.Sin(angle - arrowAngle));
                    int arrowHead2X = (int)(arrow.EndX - arrow.ArrowHeadSize * Math.Cos(angle + arrowAngle));
                    int arrowHead2Y = (int)(arrow.EndY - arrow.ArrowHeadSize * Math.Sin(angle + arrowAngle));

                    e.Graphics.DrawLine(pen, arrow.EndX, arrow.EndY, arrowHead1X, arrowHead1Y);
                    e.Graphics.DrawLine(pen, arrow.EndX, arrow.EndY, arrowHead2X, arrowHead2Y);
                }
            }
        }


        public struct Arrow
        {
            public int StartX;
            public int StartY;
            public int EndX;
            public int EndY;
            public int ArrowHeadSize;
        }

        internal static class NativeMethods
        {
            public const int GWL_EXSTYLE = -20;
            public const int WS_EX_TRANSPARENT = 0x20;
            public const int WS_EX_LAYERED = 0x00080000;

            [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr", SetLastError = true)]
            public static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

            [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr", SetLastError = true)]
            public static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

            [DllImport("user32.dll", EntryPoint = "GetWindowLong", SetLastError = true)]
            public static extern IntPtr GetWindowLong(IntPtr hWnd, int nIndex);

            [DllImport("user32.dll", EntryPoint = "SetWindowLong", SetLastError = true)]
            public static extern IntPtr SetWindowLong(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

            public static IntPtr GetWindowLongPtrFallback(IntPtr hWnd, int nIndex)
            {
                return IntPtr.Size == 8 ? GetWindowLongPtr(hWnd, nIndex) : GetWindowLong(hWnd, nIndex);
            }

            public static IntPtr SetWindowLongPtrFallback(IntPtr hWnd, int nIndex, IntPtr dwNewLong)
            {
                return IntPtr.Size == 8 ? SetWindowLongPtr(hWnd, nIndex, dwNewLong) : SetWindowLong(hWnd, nIndex, dwNewLong);
            }
        }
    }
}
