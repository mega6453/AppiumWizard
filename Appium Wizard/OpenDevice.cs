using NLog;

namespace Appium_Wizard
{
    public class OpenDevice
    {
        CommonProgress commonProgress = new CommonProgress();

        public string WDAsessionId = "", UIAutomatorSessionId = "", URL;
        int width, height, proxyPort, screenServerPort;
        public string IPAddress = "localhost";
        string deviceName, udid, OSType, OSVersion, connectionType, deviceModel;
        bool isScreenServerStarted = false;
        string title;
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        public OpenDevice(string udid, string selectedOS, string selectedVersion, string selectedDeviceName, string connectionType, string deviceIPAddress)
        {
            this.udid = udid;
            this.deviceName = selectedDeviceName;
            this.OSType = selectedOS;
            this.OSVersion = selectedVersion;
            this.connectionType = connectionType;
            var screeSize = getDeviceScreenSize(udid);
            this.deviceModel = getDeviceModel(udid);
            this.width = screeSize.Item1;
            this.height = screeSize.Item2;
            title = "Opening " + deviceName;
            if (OSType.Equals("Android") && connectionType.Equals("Wi-Fi"))
            {
                this.udid = deviceIPAddress;
            }
        }

        public (int, int) getDeviceScreenSize(string udid)
        {
            try
            {
                var devicesList = Database.QueryDataFromDevicesTable();
                foreach (var dictionary in devicesList)
                {
                    if (dictionary["UDID"].Equals(udid))
                    {
                        int Width = int.Parse(dictionary["Width"]);
                        int Height = int.Parse(dictionary["Height"]);
                        return (Width, Height);
                    }
                }
            }
            catch (Exception)
            {
            }
            return (0, 0);
        }

        public string getDeviceModel(string udid)
        {
            try
            {
                var devicesList = Database.QueryDataFromDevicesTable();
                foreach (var dictionary in devicesList)
                {
                    if (dictionary["UDID"].Equals(udid))
                    {
                        return dictionary["Model"].ToString();
                    }
                }
            }
            catch (Exception)
            {
            }
            return "";
        }


        public async Task<bool> StartBackgroundTasks()
        {
            try
            {
                commonProgress.Owner = MainScreen.main;
                commonProgress.EnableCancel();
                commonProgress.Show();
                commonProgress.UpdateStepLabel(title, "Initializing...", 5);
                Task work = OSType.Equals("Android") ? SetupAndroidScreenMirroring() : ExecuteiOSBackgroundMethod();
                if (await Task.WhenAny(work, commonProgress.CancelRequested) != work)
                {
                    // Cancelled: give the running step a short time to finish, then give up on it.
                    // An abandoned step keeps running but stops at its next StopIfCancelled check.
                    if (await Task.WhenAny(work, Task.Delay(CancelGracePeriodMs)) != work)
                    {
                        Logger.Warn("Current step did not finish within grace period after cancel, abandoning : " + udid);
                    }
                }
                else
                {
                    await work;
                }
                if (commonProgress.IsCancelled)
                {
                    Logger.Info("Opening device cancelled by user : " + udid);
                    isScreenServerStarted = false;
                    commonProgress.Close();
                }
                else if (isScreenServerStarted)
                {
                    commonProgress.UpdateStepLabel(title, "Screen server started...", 90);
                    InitializeScreenControl(commonProgress);
                }
                else
                {
                    commonProgress.Close();
                    // ShowMessage("Please restart device and try again.", "Failed starting screen server", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            catch (Exception)
            {
            }
            return isScreenServerStarted;
        }

        // How long to wait for the running step after Cancel before closing the popup anyway.
        private const int CancelGracePeriodMs = 10000;

        // Suppresses dialogs once the user cancelled, so leftover steps don't pop up errors.
        private DialogResult ShowMessage(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon)
        {
            if (commonProgress.IsCancelled)
            {
                Logger.Info("Suppressed message after cancel: " + caption + " - " + text);
                return DialogResult.No;
            }
            return MessageBox.Show(text, caption, buttons, icon);
        }

        // Step-boundary check; returns true if the user cancelled and the caller should stop.
        private bool StopIfCancelled()
        {
            if (!commonProgress.IsCancelled)
            {
                return false;
            }
            Logger.Info("Opening device cancelled by user, stopping : " + udid);
            isScreenServerStarted = false;
            return true;
        }

        public static Dictionary<string, Dictionary<object, object>> deviceDetails = new Dictionary<string, Dictionary<object, object>>();
        Dictionary<object, object> keyValuePairs;


        private async Task ExecuteiOSBackgroundMethod()
        {
            bool usePreInstalledWDA = MainScreen.UDIDPreInstalledWDA.ContainsKey(udid);
            Logger.Info("usePreInstalledWDA : " + usePreInstalledWDA);
            await Task.Run(() =>
            {
                try
                {
                    var deviceList = iOSMethods.GetInstance().GetListOfDevicesUDID();
                    if (!deviceList.Contains(udid))
                    {
                        ShowMessage("Device not found. Please re-connect the device and try again.", "Device Not Found", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        isScreenServerStarted = false;
                        return;
                    }
                    if (StopIfCancelled()) return;
                    if (deviceDetails.ContainsKey(udid))
                    {
                        Logger.Info("deviceDetails.ContainsKey : " + udid);
                        proxyPort = (int)deviceDetails[udid]["proxyPort"];
                        screenServerPort = (int)deviceDetails[udid]["screenPort"];
                        width = (int)deviceDetails[udid]["width"];
                        height = (int)deviceDetails[udid]["height"];
                    }
                    else
                    {
                        Logger.Info("deviceDetails does not contain : " + udid);
                        proxyPort = Common.GetFreePort();
                        screenServerPort = Common.GetFreePort();
                    }
                    commonProgress.UpdateStepLabel(title, "Starting iOS Proxy Server...", 10);
                    if (connectionType.Equals("Wi-Fi"))
                    {
                        Logger.Info("connectionType.Equals(\"Wi-Fi\"), Start Go-iOS Proxy server");
                        iOSAsyncMethods.GetInstance().StartiOSProxyServer(udid, proxyPort, 8100);
                        iOSAsyncMethods.GetInstance().StartiOSProxyServer(udid, screenServerPort, 9100);
                    }
                    else
                    {
                        Logger.Info("connectionType NOT Equals(\"Wi-Fi\"), Start iProxy server");
                        Common.KillProcessByPortNumber(proxyPort);
                        Common.KillProcessByPortNumber(screenServerPort);
                        iOSAsyncMethods.GetInstance().StartiProxyServer(udid, proxyPort, 8100, screenServerPort, 9100);
                    }
                    if (StopIfCancelled()) return;
                    commonProgress.UpdateStepLabel(title, "Checking if WebDriverAgent already running...", 15);
                    WDAsessionId = iOSAPIMethods.GetWDASessionID("http://localhost:" + proxyPort);
                    if (StopIfCancelled()) return;
                    if (!WDAsessionId.Equals("nosession"))
                    {
                        if (width == 0 | height == 0)
                        {
                            commonProgress.UpdateStepLabel(title, "Getting device screen size...", 80);
                            var screenSize = iOSAPIMethods.GetScreenSize(proxyPort);
                            if (screenSize.Item1 == 0)
                            {
                                commonProgress.Close();
                                isScreenServerStarted = false;
                                ShowMessage("Unable to get Screen Size. Please restart device and Appium Wizard and then try again.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                return;
                            }
                            width = screenSize.Item1;
                            height = screenSize.Item2;
                        }
                        commonProgress.UpdateStepLabel(title, "Starting device screen streaming...", 85);
                        isScreenServerStarted = true;
                    }
                    else
                    {
                        bool wdaCheck = false; bool profileCheck = false;
                        commonProgress.UpdateStepLabel(title, "Checking if WebDriverAgent installed...", 20);
                        bool isInstalled = iOSMethods.GetInstance().iSWDAInstalled(udid);
                        if (usePreInstalledWDA)
                        {
                            if (isInstalled)
                            {
                                wdaCheck = true;
                                Logger.Info("wda installed");
                            }
                            else
                            {
                                wdaCheck = false;
                                Logger.Info("wda not installed");
                                profileCheck = iOSMethods.GetInstance().isProfileAvailableToSign(udid).Item1;
                                Logger.Info("isProfileAvailableToSign: " + profileCheck);
                            }
                        }
                        else
                        {
                            //commonProgress.UpdateStepLabel(title, "Checking if latest version of WebDriverAgent installed...", 10);
                            wdaCheck = iOSMethods.GetInstance().isLatestVersionWDAInstalled(udid);
                            Logger.Info("isLatestVersionWDAInstalled:" + wdaCheck);
                            commonProgress.UpdateStepLabel(title, "Checking if provisioning profile available to sign WDA...", 25);
                            profileCheck = iOSMethods.GetInstance().isProfileAvailableToSign(udid).Item1;
                            if (isInstalled && !wdaCheck && !profileCheck) // WDA installed but not latest version and profile not available to sign.
                            {
                                Logger.Info("WDA installed but not latest version and profile not available to sign, so considering WDA available");
                                wdaCheck = true;  // considering WDA available, so that it won't try to install again and not throw error saying no profile found.
                            }
                        }
                        if (StopIfCancelled()) return;
                        if (wdaCheck | profileCheck)
                        {
                            keyValuePairs = new Dictionary<object, object>();
                            bool installedNow = false;
                            bool isRunning = false;
                            bool installationTried = false;
                            if (!wdaCheck)
                            {
                                if (usePreInstalledWDA)
                                {
                                    commonProgress.UpdateStepLabel(title, "No Pre-Installed WDA(" + MainScreen.UDIDPreInstalledWDA[udid] + ")found. Please wait, while installing WDA...", 35);
                                }
                                else
                                {
                                    commonProgress.UpdateStepLabel(title, "Please wait while installing WebDriverAgent, this may take some time...", 35);
                                }
                                installedNow = iOSMethods.GetInstance().InstallWDA(udid);
                                installationTried = true;
                            }
                            if (StopIfCancelled()) return;
                            if (!installedNow && installationTried)
                            {
                                commonProgress.Close();
                                isScreenServerStarted = false;
                                ShowMessage("Unable to Install WebDriverAgentRunner. Go to Tools->iOS profile management -> Delete all the profiles, add again and then try opening the device.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                return;
                            }
                            if (installedNow)
                            {
                                isRunning = false;
                            }
                            else
                            {
                                isRunning = iOSAPIMethods.IsWDARunning(proxyPort);
                            }
                            if (StopIfCancelled()) return;
                            if (isRunning)
                            {
                                commonProgress.UpdateStepLabel(title, "Getting device screen size...", 80);
                                var screenSize = iOSAPIMethods.GetScreenSize(proxyPort);
                                if (screenSize.Item1 == 0)
                                {
                                    commonProgress.Close();
                                    isScreenServerStarted = false;
                                    ShowMessage("Unable to get Screen Size. Please restart device and Appium Wizard and then try again.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                    return;
                                }
                                width = screenSize.Item1;
                                height = screenSize.Item2;
                                commonProgress.UpdateStepLabel(title, "Starting device screen streaming...", 85);
                                isScreenServerStarted = true;
                                keyValuePairs["proxyPort"] = proxyPort;
                                keyValuePairs["screenPort"] = screenServerPort;
                                keyValuePairs["sessionId"] = WDAsessionId;
                                keyValuePairs["width"] = width;
                                keyValuePairs["height"] = height;
                                deviceDetails.Remove(udid);
                                deviceDetails[udid] = keyValuePairs;
                                if (MainScreen.udidProxyPort.ContainsKey(udid))
                                {
                                    MainScreen.udidProxyPort[udid] = proxyPort;
                                }
                                else
                                {
                                    MainScreen.udidProxyPort[udid] = proxyPort;
                                }
                                if (MainScreen.udidScreenPort.ContainsKey(udid))
                                {
                                    MainScreen.udidScreenPort[udid] = screenServerPort;
                                }
                                else
                                {
                                    MainScreen.udidScreenPort[udid] = screenServerPort;
                                }
                            }
                            else
                            {
                                Version deviceVersion = new Version(OSVersion);
                                Logger.Info(deviceVersion);
                                Version version17Plus = new Version("17.0.0");
                                if (deviceVersion >= version17Plus)
                                {
                                    Logger.Info("device version >= 17.0.0 , so creating tunnel");
                                    commonProgress.UpdateStepLabel(title, "Please wait while creating tunnel, This may take few seconds...", 50);
                                    bool isTunnelStarted = iOSAsyncMethods.GetInstance().CreateTunnelGo(false);
                                    if (StopIfCancelled()) return;
                                    if (isTunnelStarted)
                                    {
                                        Logger.Info("tunnel started");
                                        iOSMethods.isGo = true;
                                        iOSAsyncMethods.isGo = true;
                                    }
                                    else
                                    {
                                        var result = ShowMessage("Tunnel creation failed. Running with admin rights may work. Do you want to try with admin privilege?", "Error", MessageBoxButtons.YesNo, MessageBoxIcon.Error);
                                        if (result == DialogResult.Yes)
                                        {
                                            Logger.Info("Clicked yes to create tunnel with admin rights.");
                                            if (!File.Exists(FilesPath.pymd3FilePath))
                                            {
                                                iOSMethods.GetInstance().ShowPymd3MissingMessage();
                                                isScreenServerStarted = false;
                                                ShowMessage("Please try again after extracting the fallback tool.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                                return;
                                            }
                                            isTunnelStarted = iOSAsyncMethods.GetInstance().CreateTunnelPy();
                                            Logger.Info("isTunnelStarted - " + isTunnelStarted);
                                            if (isTunnelStarted)
                                            {
                                                iOSMethods.isGo = false;
                                                iOSAsyncMethods.isGo = false;
                                            }
                                            else
                                            {
                                                commonProgress.Close();
                                                isScreenServerStarted = false;
                                                ShowMessage("Tunnel creation failed.\n\nIf Admin permission not given, Please provide admin permission when system prompts.\n\nIf Admin permission given, Please try again after restarting Appium Wizard/System.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                                return;
                                            }
                                        }
                                        else
                                        {
                                            isScreenServerStarted = false;
                                            return;
                                        }
                                    }
                                }
                                if (StopIfCancelled()) return;
                                commonProgress.UpdateStepLabel(title, "Checking if developer disk image mounted...", 55);
                                if (!iOSMethods.GetInstance().isImageMounted(udid))
                                {
                                    commonProgress.UpdateStepLabel(title, "Mounting developer disk image. Please wait, this may take some time...", 60);
                                    var output = iOSMethods.GetInstance().MountImage(udid);
                                    if (StopIfCancelled()) return;

                                    if (!iOSMethods.GetInstance().isImageMountSuccess(output))
                                    {
                                        // Handle personalized DDI download for iOS 17+/26+
                                        if (output.Contains("Downloading personalized DDI"))
                                        {
                                            commonProgress.UpdateStepLabel(title, "Downloading personalized developer disk image for iOS 17+/26+. This may take a few minutes...", 65);
                                        }

                                        if (output.Contains("MountImage: failed to get signature from Apple"))
                                        {
                                            commonProgress.Close();
                                            isScreenServerStarted = false;
                                            ShowMessage("Mounting image failed. Please check your internet connection and try again.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                            return;
                                        }

                                        // Check for identity mismatch error (fallback if personalized DDI also failed)
                                        if ((output.Contains("could not find identity") || output.Contains("findIdentity: failed")) && output.Contains("Failed to download personalized DDI"))
                                        {
                                            commonProgress.Close();
                                            isScreenServerStarted = false;
                                            ShowMessage("Failed to mount developer disk image. The personalized DDI download failed.\nPlease check your internet connection and try again.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                            return;
                                        }
                                    }
                                    if (!iOSMethods.GetInstance().isImageMounted(udid))
                                    {
                                        Logger.Info("Image not mounted after first attempt, trying again...");
                                        commonProgress.UpdateStepLabel(title, "Developer disk image not mounted. Retrying mount...", 62);
                                        var retryOutput = iOSMethods.GetInstance().MountImage(udid);
                                        Logger.Info("Retry mount output: " + retryOutput);

                                        // Wait a bit for mount to complete
                                        Thread.Sleep(2000);
                                        if (StopIfCancelled()) return;

                                        // Check again if mounted
                                        if (!iOSMethods.GetInstance().isImageMounted(udid))
                                        {
                                            commonProgress.Close();
                                            isScreenServerStarted = false;
                                            Logger.Error("Failed to mount developer disk image after retry. Output: " + retryOutput);
                                            ShowMessage("Failed to mount developer disk image.\n\nPossible causes:\n1. Device was restarted (DDI gets unmounted on restart)\n2. Internet connection issue (for iOS 17+/26+ personalized DDI)\n3. DDI files corrupted\n\nSolution:\n- Ensure device is unlocked\n- Check internet connection\n- Try again\n\nIf issue persists, delete the folder:\n" + FilesPath.devImagesPath + "iOS_DDI\nand try again to re-download the DDI.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                            return;
                                        }
                                        Logger.Info("Image mounted successfully after retry");
                                    }
                                    if (deviceVersion >= version17Plus)
                                    {
                                        if (output.Contains("tunnel not created"))
                                        {
                                            commonProgress.Close();
                                            isScreenServerStarted = false;
                                            ShowMessage("Tunnel creation failed, Unable to continue. Please try again.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                            return;
                                        }
                                    }
                                    if (output.Contains("Password Protected"))
                                    {
                                        commonProgress.Close();
                                        isScreenServerStarted = false;
                                        ShowMessage("Please Unlock your " + deviceName + " and try again.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                        return;
                                    }
                                    if (output.Contains("Developer Mode is disabled") | output.Contains("Could not start service:com.apple.testmanagerd.lockdown.secure"))
                                    {
                                        commonProgress.Close();
                                        isScreenServerStarted = false;
                                        ShowMessage("Please enable Developer Mode in your " + deviceName + " and try again.\nGo to Settings->Privacy & Security->Developer Mode->Turn ON.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                        return;
                                    }
                                    if (StopIfCancelled()) return;
                                }

                                commonProgress.UpdateStepLabel(title, "Starting WebDriverAgent, Please enter passcode if it asks...", 70);

                                // Use runwda command directly (more stable than launch command)
                                Logger.Info("Using runwda command to start WebDriverAgent");
                                WDAsessionId = iOSAsyncMethods.GetInstance().RunWebDriverAgentWithRunWDA(commonProgress, udid, proxyPort);

                                Logger.Info("WDAsessionId:" + WDAsessionId);
                                if (StopIfCancelled()) return;
                                if (WDAsessionId.Equals("Enable Developer Mode"))
                                {
                                    commonProgress.Close();
                                    isScreenServerStarted = false;
                                    ShowMessage("Please enable Developer Mode in your " + deviceName + " and try again.\nGo to Settings->Privacy & Security->Developer Mode->Turn ON.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                    return;
                                }
                                else if (WDAsessionId.Equals("Password Protected"))
                                {
                                    commonProgress.Close();
                                    isScreenServerStarted = false;
                                    ShowMessage("Please Unlock your " + deviceName + " and try again.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                    return;
                                }
                                else if (WDAsessionId.Equals("WDA Not Installed"))
                                {
                                    commonProgress.Close();
                                    isScreenServerStarted = false;
                                    ShowMessage("WebDriverAgent Not Installed.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                    return;
                                }
                                else if (WDAsessionId.Equals("nosession") | WDAsessionId.Equals("Timed out") | WDAsessionId.Equals("nosession passcode required"))
                                {
                                    commonProgress.Close();
                                    isScreenServerStarted = false;
                                    ShowMessage("Unable to launch WebDriverAgent using runwda command.\n\nPlease:\n1. Enter passcode on your " + deviceName + " when it asks\n2. Ensure Developer Mode is enabled\n3. Unlock your device before opening\n\nNote: If you see WDA running on your device, try going to the home screen and reopening the device.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                    return;
                                }
                                else if (string.IsNullOrEmpty(WDAsessionId) | WDAsessionId.Equals("unhandled"))
                                {
                                    commonProgress.Close();
                                    isScreenServerStarted = false;
                                    ShowMessage("Unhandled Exception - Try launching WebDriverAgent manually and try opening the device.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                    return;
                                }
                                else if (!WDAsessionId.Equals("nosession"))
                                {
                                    iOSAPIMethods.GoToHome(proxyPort);
                                    commonProgress.UpdateStepLabel(title, "Getting device screen size...", 80);
                                    var screenSize = iOSAPIMethods.GetScreenSize(proxyPort);
                                    if (screenSize.Item1 == 0)
                                    {
                                        commonProgress.Close();
                                        isScreenServerStarted = false;
                                        ShowMessage("Unable to get Screen Size. Please restart device and Appium Wizard and then try again.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                        return;
                                    }
                                    width = screenSize.Item1;
                                    height = screenSize.Item2;
                                    commonProgress.UpdateStepLabel(title, "Starting device screen streaming...", 85);
                                    isScreenServerStarted = true;
                                    keyValuePairs["proxyPort"] = proxyPort;
                                    keyValuePairs["screenPort"] = screenServerPort;
                                    keyValuePairs["sessionId"] = WDAsessionId;
                                    keyValuePairs["width"] = width;
                                    keyValuePairs["height"] = height;
                                    deviceDetails.Remove(udid);
                                    deviceDetails[udid] = keyValuePairs;
                                }
                                else
                                {
                                    iOSAsyncMethods.GetInstance().CloseTunnel();
                                    commonProgress.Close();
                                    isScreenServerStarted = false;
                                    ShowMessage("Unhandled Exception", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                    return;
                                }
                            }
                        }
                        else
                        {
                            commonProgress.Close();
                            isScreenServerStarted = false;
                            ShowMessage("No pre-installed WebDriverAgent found, and no provisioning profile is available for the device " + deviceName + "(" + udid + ").\n\nOption 1 : Install WDA manually and configure to use pre-installed WDA by right clicking on the device in the list.\n\nOption 2 : Add a provisioning profile in Tools → iOS Profile Management so that AppiumWizard can install the WDA automatically.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                            return;
                        }
                    }
                }
                catch (Exception e)
                {
                    commonProgress.Close();
                    isScreenServerStarted = false;
                    ShowMessage("Exception : " + e, "Failed to Start Screen Server", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                if (StopIfCancelled()) return;

                if (MainScreen.udidProxyPort.ContainsKey(udid))
                {
                    MainScreen.udidProxyPort[udid] = proxyPort;
                }
                else
                {
                    MainScreen.udidProxyPort[udid] = proxyPort;
                }
                if (MainScreen.udidScreenPort.ContainsKey(udid))
                {
                    MainScreen.udidScreenPort[udid] = screenServerPort;
                }
                else
                {
                    MainScreen.udidScreenPort[udid] = screenServerPort;
                }
            });
        }

        public static Dictionary<string, string> deviceSessionId = new Dictionary<string, string>();
        private async Task SetupAndroidScreenMirroring()
        {
            await Task.Run(() =>
            {
                keyValuePairs = new Dictionary<object, object>();
                string sessionIdCreatedForScreenServer = string.Empty;
                string sessionIdAvailableForAutomation = string.Empty;
                try
                {
                    // A locked wireless device may have dropped its adb connection; reconnect before setup.
                    AndroidMethods.GetInstance().EnsureWirelessDeviceConnected(udid, 3,
                        message => commonProgress.UpdateStepLabel(title, message, 3));
                    commonProgress.UpdateStepLabel(title, "Getting screen density...", 5);
                    if (!MainScreen.useScrcpy)
                    {
                        try
                        {
                            MainScreen.udidScreenDensity[udid] = AndroidMethods.GetInstance().GetScreenDensity(udid);
                        }
                        catch (Exception)
                        {
                        }
                    }
                    if (StopIfCancelled()) return;
                    commonProgress.UpdateStepLabel(title, "Checking UIAutomator installation...", 10);
                    AndroidMethods.GetInstance().UninstallOtherInstrumentationApps(udid);
                    if (StopIfCancelled()) return;
                    commonProgress.UpdateStepLabel(title, "Checking UIAutomator installation...", 15);
                    bool isUIAutomatorInstalled = AndroidMethods.GetInstance().isUIAutomatorInstalled(udid, true, 10000);
                    Logger.Info("isUIAutomatorInstalled : " + isUIAutomatorInstalled);
                    if (StopIfCancelled()) return;
                    if (!isUIAutomatorInstalled)
                    {
                        commonProgress.UpdateStepLabel(title, "Installing UIAutomator...", 30);
                        AndroidMethods.GetInstance().InstallUIAutomator(udid);
                    }
                }
                catch (Exception e)
                {
                    Logger.Error(e, "Error installing uiautomator");
                    if (MainScreen.useScrcpy)
                    {
                        ShowMessage(e.Message, "Screen mirroring will work but Object spy won't work.", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        isScreenServerStarted = true;
                    }
                    else
                    {
                        ShowMessage(e.Message, "Error installing UIAutomator, Please try again.", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        isScreenServerStarted = false;
                    }
                    return;
                }
                if (StopIfCancelled()) return;
                try
                {
                    int forwardedProxyPort =AndroidMethods.GetInstance().GetForwardedPort(udid, 6790);
                    if (forwardedProxyPort != -1)
                    {
                        proxyPort = forwardedProxyPort;
                    }
                    else
                    {
                        commonProgress.UpdateStepLabel(title, "Setting up Proxy Server...", 50);
                        proxyPort = Common.GetFreePort(8221, 8299);
                        AndroidMethods.GetInstance().StartAndroidProxyServer(proxyPort, 6790, udid);
                    }
                    if (!MainScreen.useScrcpy)// Setup screen port only for UIAutomator (scrcpy handles screen mirroring directly)
                    {
                        int forwardedScreenPort = AndroidMethods.GetInstance().GetForwardedPort(udid, 7810);
                        if (forwardedScreenPort != -1)
                        {
                            screenServerPort = forwardedScreenPort;
                        }
                        else
                        {
                            commonProgress.UpdateStepLabel(title, "Setting up Proxy Server...", 60);
                            screenServerPort = Common.GetFreePort();
                            AndroidMethods.GetInstance().StartAndroidProxyServer(screenServerPort, 7810, udid);
                        }
                    }                    
                    if (StopIfCancelled()) return;
                    commonProgress.UpdateStepLabel(title, "Checking UIAutomator running status...", 70);
                    bool IsUIAutomatorRunning = AndroidMethods.GetInstance().IsUIAutomatorRunning(udid);
                    if (!IsUIAutomatorRunning)
                    {
                        commonProgress.UpdateStepLabel(title, "Starting UIAutomator...", 75);
                        AndroidAsyncMethods.GetInstance().StartUIAutomatorServer(udid);
                        sessionIdCreatedForScreenServer = AndroidAPIMethods.CreateSession(proxyPort);
                    }
                    else
                    {
                        commonProgress.UpdateStepLabel(title, "Checking for existing session...", 75);
                        bool isSessionCreated = false, isItValidSession = false;
                        if (deviceSessionId.ContainsKey(udid))
                        {
                            Logger.Info("deviceSessionId.ContainsKey(udid) : " + udid);
                            AndroidAPIMethods.DeleteSession(proxyPort);
                        }
                        else
                        {
                            Logger.Info("deviceSessionId does not ContainsKey(udid) : " + udid);
                            sessionIdAvailableForAutomation = AndroidAPIMethods.GetSessionID(proxyPort);
                            isSessionCreated = !sessionIdAvailableForAutomation.Equals("nosession");
                        }
                        if (isSessionCreated)
                        {
                            string androidId = AppiumServerSetup.GetAndroidId(proxyPort, sessionIdAvailableForAutomation);
                            isItValidSession = AppiumServerSetup.isExpectedDataAvailableInSessionDetails(udid,androidId);
                            if (isItValidSession == false)
                            {
                                isSessionCreated = false;
                            }
                        }
                        if (!isItValidSession)
                        {
                            commonProgress.UpdateStepLabel(title, "Restarting UIAutomator...", 80);
                            AndroidMethods.GetInstance().StopUIAutomator(udid);
                            AndroidAsyncMethods.GetInstance().StartUIAutomatorServer(udid);
                            sessionIdCreatedForScreenServer = AndroidAPIMethods.CreateSession(proxyPort);
                        }
                    }
                    if (StopIfCancelled()) return;
                    if (sessionIdCreatedForScreenServer != string.Empty)
                    {
                        deviceSessionId[udid] = sessionIdCreatedForScreenServer;
                        UIAutomatorSessionId = sessionIdCreatedForScreenServer;
                        isScreenServerStarted = true;
                    }
                    else if (sessionIdAvailableForAutomation != string.Empty)
                    {
                        UIAutomatorSessionId = sessionIdAvailableForAutomation;
                        isScreenServerStarted = true;
                    }
                    else
                    {
                        if (MainScreen.useScrcpy)
                        {
                            ShowMessage("Screen mirroring will work but Object spy won't work.", "Screen mirroring", MessageBoxButtons.OK, MessageBoxIcon.Error);
                            isScreenServerStarted = true;
                        }
                        else
                        {
                            isScreenServerStarted = false;
                        }
                    }
                    if (isScreenServerStarted)
                    {
                        commonProgress.UpdateStepLabel(title, "Starting device screen streaming...", 85);
                        if (!deviceDetails.ContainsKey(udid))
                        {
                            keyValuePairs["proxyPort"] = proxyPort;
                            if (!MainScreen.useScrcpy)
                            {
                                keyValuePairs["screenPort"] = screenServerPort;
                            }
                            deviceDetails.TryAdd(udid, keyValuePairs);
                        }
                    }
                    Thread.Sleep(2000);
                }
                catch (Exception e)
                {
                    if (MainScreen.useScrcpy)
                    {
                        ShowMessage("Screen mirroring will work but Object spy won't work.", "Screen mirroring", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        isScreenServerStarted = true;
                    }
                    else
                    {
                        isScreenServerStarted = false;
                        ShowMessage(e.Message, "Failed starting screen server", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }                    
                }
            });
        }

        private async void InitializeScreenControl(CommonProgress commonProgress)
        {
            ScreenControl screenForm;
            if (OSType.Equals("Android"))
            {
                screenForm = new ScreenControl(OSType, OSVersion, udid, width, height, UIAutomatorSessionId, deviceName, proxyPort, screenServerPort, deviceModel, MainScreen.useScrcpy);

            }
            else
            {
                screenForm = new ScreenControl(OSType, OSVersion, udid, width, height, WDAsessionId, deviceName, proxyPort, screenServerPort, deviceModel, false);
            }
            screenForm.Name = udid;
            commonProgress.UpdateStepLabel(title, "Loading the screen...", 95);
            await screenForm.SetupScreenSharing();
            commonProgress.UpdateStepLabel(title, "Screen sharing started...", 100);
            commonProgress.Close();
            screenForm.Show();
        }
    }
}
