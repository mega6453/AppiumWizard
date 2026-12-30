using Newtonsoft.Json;
using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Appium_Wizard
{
    public partial class Server_Settings : Form
    {
        int portNumber;
        public static string logLevelFromDB = string.Empty;
        public static string finalCommandFromDB = string.Empty;
        public static string argsCommandFromDB = string.Empty;
        public static string capsCommandFromDB = string.Empty;
        public static string serverCLICommand = string.Empty;
        public static string finalCommand = string.Empty;
        string serverNumber = string.Empty;
        private bool isFormInitialized = false;
        private sealed record ToggleOption(string Name, string CommandText);

        // To add a new toggle, add a line here. Name is shown in the dropdown and saved in the database.
        private static readonly ToggleOption[] CapabilityOptions =
        {
            new("skipServerInstallation", @"""appium:skipServerInstallation"":true"),
            new("skipDeviceInitialization", @"""appium:skipDeviceInitialization"":true"),
            new("skipLogcatCapture", @"""appium:skipLogcatCapture"":true"),
            new("skipUnlock", @"""appium:skipUnlock"":true")
        };
        private static readonly ToggleOption[] ServerArgOptions =
        {
            new("useAllPlugins", "--use-plugins=all")
        };

        private readonly HashSet<string> selectedOptions = new HashSet<string>();
        private CheckedListBox capabilitiesList = null!;
        private CheckedListBox serverArgsList = null!;
        public Server_Settings(string serverNumber, int portNumber)
        {
            this.serverNumber = serverNumber;
            this.portNumber = portNumber;
            InitializeComponent();
            capabilitiesList = CreateOptionsDropDown(capabilitiesDropDownButton, "Capabilities", CapabilityOptions);
            serverArgsList = CreateOptionsDropDown(serverArgsDropDownButton, "Server Args", ServerArgOptions);
        }

        private void ServerArgsLink_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            try
            {
                ProcessStartInfo psInfo = new ProcessStartInfo
                {
                    FileName = "https://appium.io/docs/en/latest/cli/args/",
                    UseShellExecute = true
                };
                Process.Start(psInfo);
                GoogleAnalytics.SendEvent("ServerArgsLink_LinkClicked");
            }
            catch (Exception exception)
            {
                GoogleAnalytics.SendExceptionEvent("ServerArgsLink_LinkClicked", exception.Message);
            }
        }

        private void Server_Settings_Load(object sender, EventArgs e)
        {
            this.Text = "Server Settings - " + portNumber;
            if (Database.QueryDataFromServerFinalCommandTable().ContainsKey(serverNumber))
            {
                finalCommandFromDB = Database.QueryDataFromServerFinalCommandTable()[serverNumber];
            }
            if (Database.QueryDataFromServerArgsTable().ContainsKey(serverNumber))
            {
                argsCommandFromDB = Database.QueryDataFromServerArgsTable()[serverNumber];
            }
            if (Database.QueryDataFromServerCapsTable().ContainsKey(serverNumber))
            {
                capsCommandFromDB = Database.QueryDataFromServerCapsTable()[serverNumber];
            }
            if (Database.QueryDataFromlogLevelTable().ContainsKey(serverNumber))
            {
                logLevelFromDB = Database.QueryDataFromlogLevelTable()[serverNumber];
                SelectRadioButtonBasedOnValue(logLevelFromDB);
            }

            // Load skip options
            try
            {
                if (Database.QueryDataFromSkipOptionsTable().ContainsKey(serverNumber))
                {
                    string skipOptionsFromDB = Database.QueryDataFromSkipOptionsTable()[serverNumber];
                    LoadOptionsFromString(skipOptionsFromDB);
                }
            }
            catch (Exception)
            {
                // Table might not exist yet, ignore
            }

            ServerArgsRichTextBox.Text = argsCommandFromDB;
            DefaultCapabilitiesRichTextBox.Text = capsCommandFromDB;

            finalCommandFromDB = finalCommandFromDB.Replace("}\"", "}\"\"").Replace("\"{", "\"\"{");
            finalCommandFromDB = finalCommandFromDB.Replace("\"\"", "\"");
            if (!finalCommandFromDB.Contains("--port"))
            {
                finalCommandFromDB = finalCommandFromDB + " --port " + portNumber;
            }
            if (!finalCommandFromDB.Contains("-dc"))
            {
                finalCommandFromDB = finalCommandFromDB + $@" -dc ""{{""appium:webDriverAgentUrl"":""http://localhost:webDriverAgentProxyPort""}}""";
            }
            FinalCommandRichTextBox.Text = finalCommandFromDB.Replace("\n", string.Empty);
            isFormInitialized = true;
        }

        private void LoadOptionsFromString(string savedOptions)
        {
            var savedNames = savedOptions.Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
            CheckOptions(capabilitiesList, savedNames.Contains);
            CheckOptions(serverArgsList, savedNames.Contains);
        }

        private static void CheckOptions(CheckedListBox list, Func<string, bool> isChecked)
        {
            for (int i = 0; i < list.Items.Count; i++)
            {
                list.SetItemChecked(i, isChecked((string)list.Items[i]));
            }
        }

        private string GetSelectedOptionsString()
        {
            return string.Join(",", CapabilityOptions.Concat(ServerArgOptions).Select(option => option.Name).Where(selectedOptions.Contains));
        }

        private void SelectRadioButtonBasedOnValue(string value)
        {
            switch (value)
            {
                case "info":
                    infoRadioButton.Checked = true;
                    break;
                case "error":
                    errorRadioButton.Checked = true;
                    break;
                case "debug":
                    debugRadioButton.Checked = true;
                    break;
                default:
                    infoRadioButton.Checked = true;
                    errorRadioButton.Checked = false;
                    debugRadioButton.Checked = false;
                    break;
            }
        }

        private void ServerArgs_TextChanged(object sender, EventArgs e)
        {
            UpdateFinalCommand();
        }

        private void DefaultCapabilities_TextChanged(object sender, EventArgs e)
        {
            UpdateFinalCommand();
        }

        string updatedCapabilities = string.Empty;
        string serverArgsText = string.Empty;
        private void UpdateFinalCommand()
        {
            serverArgsText = ServerArgsRichTextBox.Text;

            bool isValid = MergeCapabilities(out string capabilitiesJson, out List<string> overriddenKeys, out _);
            updatedCapabilities = $@"-dc ""{capabilitiesJson}""";
            if (!isValid)
            {
                capabilitiesWarningLabel.Text = "Default Capabilities is not valid JSON";
            }
            else
            {
                capabilitiesWarningLabel.Text = overriddenKeys.Count > 0 ? "Dropdown overrides " + string.Join(", ", overriddenKeys) : string.Empty;
            }

            string commandArgs = AddSelectedServerArgs(serverArgsText, out List<string> overriddenArgs);
            serverArgsWarningLabel.Text = overriddenArgs.Count > 0 ? "Dropdown overrides " + string.Join(", ", overriddenArgs) : string.Empty;

            serverCLICommand = $@"appium --port {portNumber} {commandArgs} {updatedCapabilities}";
            FinalCommandRichTextBox.Text = serverCLICommand.Replace("\n", string.Empty);
        }

        private bool MergeCapabilities(out string json, out List<string> overriddenKeys, out string error)
        {
            var tickedCapabilities = CapabilityOptions.Where(option => selectedOptions.Contains(option.Name)).Select(option => option.CommandText);
            return CapabilityMerger.TryMerge(DefaultCapabilitiesRichTextBox.Text, tickedCapabilities, out json, out overriddenKeys, out error);
        }

        private string AddSelectedServerArgs(string typedArgs, out List<string> overriddenArgs)
        {
            overriddenArgs = new List<string>();
            foreach (ToggleOption option in ServerArgOptions.Where(option => selectedOptions.Contains(option.Name)))
            {
                // Replace the same flag if it is also typed in Server Args, so it is not passed twice
                string flag = option.CommandText.Split('=')[0];
                string typedFlag = Regex.Escape(flag) + @"(?![\w-])(?:(?:=|\s+)[^\s-]\S*)?";
                if (Regex.Matches(typedArgs, typedFlag).Any(match => match.Value != option.CommandText))
                {
                    overriddenArgs.Add(flag);
                }
                typedArgs = $"{Regex.Replace(typedArgs, typedFlag, string.Empty).Trim()} {option.CommandText}".Trim();
            }
            return typedArgs;
        }

        private CheckedListBox CreateOptionsDropDown(Button button, string title, ToggleOption[] options)
        {
            var list = new CheckedListBox
            {
                CheckOnClick = true,
                BorderStyle = BorderStyle.None,
                IntegralHeight = false,
                Font = Font
            };
            list.Items.AddRange(options.Select(option => option.Name).ToArray());
            list.ItemCheck += (sender, e) =>
            {
                // CheckedItems is not updated yet when this event fires, so track the selection here
                if (e.NewValue == CheckState.Checked)
                {
                    selectedOptions.Add(options[e.Index].Name);
                }
                else
                {
                    selectedOptions.Remove(options[e.Index].Name);
                }
                int selectedCount = options.Count(option => selectedOptions.Contains(option.Name));
                button.Text = $"{title} ({selectedCount}) ▼";
                if (isFormInitialized)
                {
                    UpdateFinalCommand();
                }
            };

            var host = new ToolStripControlHost(list)
            {
                AutoSize = false,
                Margin = Padding.Empty,
                Size = new Size(Math.Max(button.Width, list.PreferredSize.Width), list.ItemHeight * list.Items.Count + 4)
            };
            var dropDown = new ToolStripDropDown { Padding = new Padding(1) };
            dropDown.Items.Add(host);
            components!.Add(dropDown);
            button.Click += (sender, e) => dropDown.Show(button, 0, button.Height);
            return list;
        }

        private void capabilitiesExampleButton_Click(object sender, EventArgs e)
        {
            MessageBox.Show("Enter a valid JSON string in Default Capabilities.\n\nE.g. {\"appium:newCommandTimeout\": 0, \"appium:noReset\": true}", "Default Capabilities", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }


        private void cancelButton_Click(object sender, EventArgs e)
        {
            this.Close();
        }

        private void applyButton_Click(object sender, EventArgs e)
        {
            if (!MergeCapabilities(out _, out _, out string error))
            {
                MessageBox.Show("Default Capabilities is not valid JSON. Please fix it and try again.\n\n" + error, "Invalid JSON", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            string currentText = FinalCommandRichTextBox.Text;
            finalCommand = $@"{currentText.Replace("\"", "\"\"")}";
            finalCommand = $@"{finalCommand.Replace("\"\"{", "\"{").Replace("}\"\"", "}\"")}";
            Database.UpdateDataIntoServerArgsTable(serverNumber, serverArgsText);
            Database.UpdateDataIntoServerCapsTable(serverNumber, DefaultCapabilitiesRichTextBox.Text);
            Database.UpdateDataIntoServerFinalCommandTable(serverNumber, finalCommand);
            UpdateLogLevel(serverNumber);

            // Save skip options
            try
            {
                Database.UpdateDataIntoSkipOptionsTable(serverNumber, GetSelectedOptionsString());
            }
            catch (Exception)
            {
                // Table might not exist yet, ignore
            }

            MessageBox.Show("Please Stop and Start the Server to use the updated command.", "Restart Server", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            GoogleAnalytics.SendEvent("applyButton_Click");
            this.Close();
        }
        private void UpdateLogLevel(string serverNumber)
        {
            string selectedValue = null;
            if (infoRadioButton.Checked)
            {
                selectedValue = infoRadioButton.Text;
            }
            else if (errorRadioButton.Checked)
            {
                selectedValue = errorRadioButton.Text;
            }
            else if (debugRadioButton.Checked)
            {
                selectedValue = debugRadioButton.Text;
            }
            if (selectedValue != null)
            {
                Database.UpdateDataIntoLogLevelTable(serverNumber, selectedValue);
            }
            else
            {
                MessageBox.Show("Please select a log level.");
            }
        }

        private void resetButton_Click(object sender, EventArgs e)
        {
            CheckOptions(capabilitiesList, _ => false);
            CheckOptions(serverArgsList, _ => false);
            ServerArgsRichTextBox.Text = "--allow-cors --allow-insecure=adb_shell";
            DefaultCapabilitiesRichTextBox.Text = "";
            FinalCommandRichTextBox.Text = $@"appium --port {portNumber} {ServerArgsRichTextBox.Text}" + $@" -dc ""{{""appium:webDriverAgentUrl"":""http://localhost:webDriverAgentProxyPort""}}""";
            infoRadioButton.Checked = true;
            GoogleAnalytics.SendEvent("resetButton_Click");
        }

        private void sessionCapabilityToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                ProcessStartInfo psInfo = new ProcessStartInfo
                {
                    FileName = "https://appium.io/docs/en/latest/guides/caps/",
                    UseShellExecute = true
                };
                Process.Start(psInfo);
                GoogleAnalytics.SendEvent("sessionCapabilityToolStripMenuItem_Click");
            }
            catch (Exception exception)
            {
                GoogleAnalytics.SendEvent("sessionCapabilityToolStripMenuItem_Click", exception.Message);
            }
        }

        private void xCUITestCapabilityToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                ProcessStartInfo psInfo = new ProcessStartInfo
                {
                    FileName = "https://appium.github.io/appium-xcuitest-driver/latest/reference/capabilities/",
                    UseShellExecute = true
                };
                Process.Start(psInfo);
                GoogleAnalytics.SendEvent("xCUITestCapabilityToolStripMenuItem_Click");
            }
            catch (Exception exception)
            {
                GoogleAnalytics.SendEvent("xCUITestCapabilityToolStripMenuItem_Click", exception.Message);
            }
        }

        private void uIAutomator2CapabilityToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                ProcessStartInfo psInfo = new ProcessStartInfo
                {
                    FileName = "https://github.com/appium/appium-uiautomator2-driver?tab=readme-ov-file#capabilities",
                    UseShellExecute = true
                };
                Process.Start(psInfo);
                GoogleAnalytics.SendEvent("uIAutomator2CapabilityToolStripMenuItem_Click");
            }
            catch (Exception exception)
            {
                GoogleAnalytics.SendEvent("uIAutomator2CapabilityToolStripMenuItem_Click", exception.Message);
            }
        }

        private void DefaultCapsLinkLabel_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            Point screenPoint = DefaultCapsLinkLabel.PointToScreen(new Point(0, DefaultCapsLinkLabel.Height));
            contextMenuStrip1.Show(screenPoint);
            GoogleAnalytics.SendEvent("DefaultCapsLinkLabel_LinkClicked");
        }

        private void debugRadioButton_CheckedChanged(object sender, EventArgs e)
        {
            if (isFormInitialized && debugRadioButton.Checked)
            {
                MessageBox.Show("Set log-level as 'Debug' only if you want more detailed logs.\n\nOtherwise, set to 'Error' or 'Info'.\n\nThe 'debug' logs will be updated every 5 seconds to reduce any performance issues.", "Log level - Debug", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void errorRadioButton_CheckedChanged(object sender, EventArgs e)
        {
            if (isFormInitialized && errorRadioButton.Checked)
            {
                MessageBox.Show("Setting the log level to 'Error' will only show critical issues.", "Log level - Error", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void infoRadioButton_CheckedChanged(object sender, EventArgs e)
        {
            if (isFormInitialized && infoRadioButton.Checked)
            {
                MessageBox.Show("Setting the log level to 'Info' will only show informational logs.\n\nThe 'info' logs will be updated every 2 seconds to reduce any performance issues.", "Log level - Info", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
    }
}
