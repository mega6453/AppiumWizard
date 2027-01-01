using Newtonsoft.Json;
using System.Data.Entity.Core.Common.CommandTrees.ExpressionBuilder;
using System.Diagnostics;
using System.Diagnostics.SymbolStore;
using System.Reflection;
using System.Text;

namespace Appium_Wizard
{
    public partial class TestRunner : Form
    {
        private List<Tuple<string, Dictionary<string, string>>> actionData = new List<Tuple<string, Dictionary<string, string>>>();
        private static Dictionary<string, string> deviceNameToUdidMap = new Dictionary<string, string>();
        private Dictionary<string, string> deviceNameToOsTypeMap = new Dictionary<string, string>();
        private Dictionary<string, string> deviceUDIDToOsTypeMap = new Dictionary<string, string>();
        private List<string> deviceNames = new List<string>();
        bool isAndroid;
        string? selectedUDID, selectedOS, selectedDeviceVersion, selectedDeviceName, selectedDeviceConnection, selectedDeviceIP, URL;
        int port;
        private CancellationTokenSource? cancellationTokenSource;
        private bool isRunning = false;
        private string scriptFilePath = string.Empty;
        private int rowIndexFromMouseDown;
        private int rowIndexOfItemUnderMouseToDrop;
        string htmlReportPath;
        string reportsFolderPath;

        public TestRunner()
        {
            InitializeComponent();
            commandGridView.Columns[0].Width = (int)(commandGridView.Width * 0.05);
            commandGridView.Columns[1].Width = (int)(commandGridView.Width * 0.95);
            propertyGridView.Columns[0].Width = (int)(propertyGridView.Width * 0.4);
            propertyGridView.Columns[1].Width = (int)(propertyGridView.Width * 0.6);
            reportsFolderPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), @"Appium Wizard\Test-Runner-Reports");
            if (!Directory.Exists(reportsFolderPath))
            {
                Directory.CreateDirectory(reportsFolderPath);
            }
        }

        private void MainForm_Load(object sender, EventArgs e)
        {
            var devicesList = Database.QueryDataFromDevicesTable();
            foreach (var device in devicesList)
            {
                string deviceName = device["Name"];
                string deviceUdid = device["UDID"];
                string osType = device["OS"]; // Assuming the database contains an "OS" field

                deviceNames.Add(deviceName);
                deviceNameToUdidMap[deviceName] = deviceUdid; // Populate the mapping
                deviceNameToOsTypeMap[deviceName] = osType;   // Populate the OS type mapping
                deviceUDIDToOsTypeMap[deviceUdid] = osType;
            }
        }

        private List<bool> actionActiveStates = new List<bool>();
        private void ComboBoxActions_SelectedIndexChanged(object sender, EventArgs e)
        {
            string selectedAction = comboBoxActions.SelectedItem.ToString();
            Dictionary<string, string> properties = new Dictionary<string, string>();

            // Add properties based on the selected action
            switch (selectedAction)
            {
                case "Click Element":
                    properties.Add("XPath", "");
                    properties.Add("Wait For Element Visible (ms)", "5000");
                    break;
                case "Click on coordinates":
                    properties.Add("X", "");
                    properties.Add("Y", "");
                    break;
                case "Long press on coordinates":
                    properties.Add("X", "");
                    properties.Add("Y", "");
                    break;
                case "Swipe on coordinates":
                case "Drag and drop on coordinates":
                    properties.Add("X", "");
                    properties.Add("Y", "");
                    properties.Add("End X", "");
                    properties.Add("End Y", "");
                    break;
                case "Send Text":
                    properties.Add("XPath", "");
                    properties.Add("Text to Enter", "");
                    properties.Add("Wait For Element Visible (ms)", "5000");
                    break;
                case "Send Text With Random Values":
                    properties.Add("XPath", "");
                    properties.Add("Text Type", "Random Number");
                    properties.Add("Number of digits/characters", "");
                    properties.Add("Wait For Element Visible (ms)", "5000");
                    break;
                case "Send Text Without Element":
                    properties.Add("Text to Enter", "");
                    break;
                case "Set Device":
                    // Set default device name
                    string defaultDeviceName = deviceNames.FirstOrDefault() ?? "";
                    properties.Add("Device Name", defaultDeviceName);
                    break;
                case "Wait for element visible":
                    properties.Add("XPath", "");
                    properties.Add("Timeout (ms)", "");
                    break;
                case "Wait for element to vanish":
                    properties.Add("XPath", "");
                    properties.Add("Timeout (ms)", "");
                    break;
                case "Sleep":
                    properties.Add("Duration (ms)", "");
                    break;
                case "Install App":
                    properties.Add("App Path", "");
                    break;
                case "Launch App":
                    properties.Add("App BundleId(iOS)/Activity(Android)", "");
                    break;
                case "Kill App":
                    properties.Add("App Package", "");
                    break;
                case "Uninstall App":
                    properties.Add("App Package", "");
                    break;
                case "Take Screenshot":
                    // No properties
                    break;
                case "Device Action":
                    properties.Add("Action", "");
                    break;
            }

            // Add the action and its properties to the data list
            actionData.Add(new Tuple<string, Dictionary<string, string>>(selectedAction, properties));
            actionActiveStates.Add(true);

            // Add the action to DataGridView1
            int rowIndex = commandGridView.Rows.Add(); // Add a new row

            // Set the Tag for "Set Device" actions when they are first created
            if (selectedAction == "Set Device")
            {
                string defaultDeviceName = deviceNames.FirstOrDefault() ?? "";
                if (!string.IsNullOrEmpty(defaultDeviceName) && deviceNameToUdidMap.ContainsKey(defaultDeviceName))
                {
                    commandGridView.Rows[rowIndex].Tag = deviceNameToUdidMap[defaultDeviceName];
                }
            }

            // **FIX: Set the formatted text instead of just the action name**
            if (selectedAction == "Take Screenshot")
            {
                commandGridView.Rows[rowIndex].Cells[1].Value = "Take Screenshot and attach it to report";
            }
            else
            {
                // Use FormatActionText to show the proper formatted text with details
                commandGridView.Rows[rowIndex].Cells[1].Value = FormatActionText(rowIndex);
            }

            commandGridView.ClearSelection();
            DataGridViewRow newRow = commandGridView.Rows[rowIndex];
            // Highlight the newly created row
            newRow.Selected = true;
            newRow.Cells[0].Value = true;
        }

        private void DataGridView1_SelectionChanged(object sender, EventArgs e)
        {
            try
            {
                if (commandGridView.SelectedRows.Count > 0)
                {
                    int selectedIndex = commandGridView.SelectedRows[0].Index;

                    // Clear DataGridView2 rows
                    propertyGridView.Rows.Clear();

                    // Load properties for the selected action
                    var selectedActionData = actionData[selectedIndex];
                    string actionName = selectedActionData.Item1; // Assuming Item1 holds the action name
                    StringBuilder propertyInfoBuilder = new StringBuilder();
                    foreach (var property in selectedActionData.Item2)
                    {
                        var row = new DataGridViewRow();
                        row.CreateCells(propertyGridView);

                        row.Cells[0].Value = property.Key;

                        if (actionName == "Send Text With Random Values" && property.Key == "Text Type")
                        {
                            // Create a ComboBox cell for the "Text Type" field
                            var validOptions = new List<string> { "Random Number", "Random Alphabets", "Random Alphanumeric" };
                            var comboBoxCell = new DataGridViewComboBoxCell
                            {
                                DataSource = validOptions
                            };

                            // Validate the value to ensure it matches one of the dropdown options
                            if (validOptions.Contains(property.Value))
                            {
                                comboBoxCell.Value = property.Value; // Set valid value
                            }
                            else
                            {
                                comboBoxCell.Value = validOptions.FirstOrDefault(); // Set to first valid option if invalid
                                                                                    // Update the underlying data to reflect the change
                                actionData[selectedIndex].Item2[property.Key] = comboBoxCell.Value?.ToString() ?? "";
                            }

                            row.Cells[1] = comboBoxCell;
                        }
                        else if (actionName == "Send Text With Random Values" && property.Key == "Number of digits/characters")
                        {
                            // Create a standard TextBox cell for "Number of digits/characters"
                            row.Cells[1].Value = property.Value;
                        }
                        else if (actionName == "Set Device" && property.Key == "Device Name")
                        {
                            // Create a ComboBox cell for the value field
                            var comboBoxCell = new DataGridViewComboBoxCell
                            {
                                DataSource = new List<string>(deviceNames) // Create a new list to avoid reference issues
                            };

                            // Validate if the device name exists in the current device list
                            if (deviceNames.Contains(property.Value))
                            {
                                comboBoxCell.Value = property.Value; // Set valid value
                                                                     // Set the Tag for existing valid device
                                if (deviceNameToUdidMap.ContainsKey(property.Value))
                                {
                                    commandGridView.Rows[selectedIndex].Tag = deviceNameToUdidMap[property.Value];
                                }
                            }
                            else
                            {
                                comboBoxCell.Value = deviceNames.FirstOrDefault(); // Set to first device or null if none
                                                                                   // Update the underlying data to reflect the change
                                string defaultDeviceName = comboBoxCell.Value?.ToString() ?? "";
                                actionData[selectedIndex].Item2[property.Key] = defaultDeviceName;

                                // **FIX: Set the Tag for the default device**
                                if (!string.IsNullOrEmpty(defaultDeviceName) && deviceNameToUdidMap.ContainsKey(defaultDeviceName))
                                {
                                    commandGridView.Rows[selectedIndex].Tag = deviceNameToUdidMap[defaultDeviceName];
                                }
                            }

                            row.Cells[1] = comboBoxCell;
                        }
                        else if (actionName == "Device Action" && property.Key == "Action")
                        {
                            var validActions = new List<string> { "Home", "Back" };
                            var comboBoxCell = new DataGridViewComboBoxCell
                            {
                                DataSource = validActions
                            };

                            // Validate if the action exists in the list
                            if (validActions.Contains(property.Value))
                            {
                                comboBoxCell.Value = property.Value; // Set valid value
                            }
                            else
                            {
                                comboBoxCell.Value = validActions.FirstOrDefault(); // Set to first valid option
                                                                                    // Update the underlying data to reflect the change
                                actionData[selectedIndex].Item2[property.Key] = comboBoxCell.Value?.ToString() ?? "";
                            }

                            row.Cells[1] = comboBoxCell;
                        }
                        else
                        {
                            // Create a standard TextBox cell for the value field
                            row.Cells[1].Value = property.Value;
                        }

                        propertyGridView.Rows.Add(row);

                        // Append property description to the label text
                        if (propertyDescriptions.ContainsKey(property.Key))
                        {
                            propertyInfoBuilder.AppendLine($"{property.Key}: {propertyDescriptions[property.Key]}");
                            propertyInfoBuilder.AppendLine();
                        }
                    }
                    // Update the propertyInfo label with the constructed information
                    propertyInfo.Text = propertyInfoBuilder.ToString();
                    ValidateFields(selectedIndex);
                    if (actionName == "Take Screenshot")
                    {
                        propertyInfo.Text = "Take Screenshot and attach it to report";
                    }
                }
            }
            catch (Exception ex)
            {
                // Log or handle exception
                Console.WriteLine(ex.Message);
                MessageBox.Show($"Error in DataGridView selection: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }


        private void DataGridView2_CellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            // Ensure a row is selected in DataGridView1 and a cell is edited in DataGridView2
            if (commandGridView.SelectedRows.Count > 0 && e.RowIndex >= 0)
            {
                int selectedIndex = commandGridView.SelectedRows[0].Index;

                // Update the property value in the data list
                var property = propertyGridView.Rows[e.RowIndex].Cells[0].Value.ToString();
                var value = propertyGridView.Rows[e.RowIndex].Cells[1].Value?.ToString() ?? "";
                actionData[selectedIndex].Item2[property] = value;
                if (property == "Device Name")
                {
                    commandGridView.Rows[selectedIndex].Tag = deviceNameToUdidMap[value];
                }

                if (property == "Text Type")
                {
                    var validOptions = new List<string> { "Random Number", "Random Alphabets", "Random Alphanumeric" };

                    // Validate the new value
                    if (!validOptions.Contains(value))
                    {
                        MessageBox.Show($"Invalid value for Text Type: {value}", "Validation Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }

                    // No need to update the key; we keep the original key ("Number of digits/characters")
                    // The value of "Number of digits/characters" will be used for all Text Types
                }


                commandGridView.Rows[selectedIndex].Cells[1].Value = FormatActionText(selectedIndex);
                ValidateFields(selectedIndex);
            }
        }

        private void RefreshPropertyGrid(int selectedIndex)
        {
            propertyGridView.Rows.Clear();

            var selectedActionData = actionData[selectedIndex];
            string actionName = selectedActionData.Item1;

            foreach (var property in selectedActionData.Item2)
            {
                var row = new DataGridViewRow();
                row.CreateCells(propertyGridView);

                row.Cells[0].Value = property.Key;

                if (actionName == "Send Text With Random Values" && property.Key == "Text Type")
                {
                    var comboBoxCell = new DataGridViewComboBoxCell
                    {
                        DataSource = new List<string> { "Random Number", "Random Alphabets", "Random Alphanumeric" }, // Dropdown options
                        Value = property.Value // Ensure this value matches one of the dropdown options
                    };

                    // Validate the value to prevent the exception
                    if (!comboBoxCell.Items.Contains(comboBoxCell.Value))
                    {
                        comboBoxCell.Value = comboBoxCell.Items[0]; // Set to the first valid option if invalid
                    }

                    row.Cells[1] = comboBoxCell;
                }
                else if (actionName == "Send Text With Random Values")
                {
                    row.Cells[1].Value = property.Value;
                }
                else
                {
                    row.Cells[1].Value = property.Value;
                }

                propertyGridView.Rows.Add(row);
            }
        }

        private void ValidateFields(int selectedIndex)
        {
            var selectedActionData = actionData[selectedIndex];
            bool hasEmptyFields = selectedActionData.Item2.Values.Any(value => string.IsNullOrWhiteSpace(value));

            if (hasEmptyFields)
            {
                commandGridView.Rows[selectedIndex].ErrorText = "Some fields are empty.";
                commandGridView.Rows[selectedIndex].DefaultCellStyle.BackColor = Color.LightPink; // Highlight row
            }
            else
            {
                commandGridView.Rows[selectedIndex].ErrorText = string.Empty;
                commandGridView.Rows[selectedIndex].DefaultCellStyle.BackColor = Color.White; // Reset row color
            }
        }

        private void DataGridView1_UserDeletingRow(object sender, DataGridViewRowCancelEventArgs e)
        {
            try
            {
                // Get the index of the row being deleted
                int rowIndex = e.Row.Index;
                // Prevent deletion of the first row
                if (rowIndex == 0)
                {
                    MessageBox.Show("You cannot delete the default row.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    e.Cancel = true;
                }
                else
                {
                    // Remove the corresponding entry from actionData
                    actionData.RemoveAt(rowIndex);
                    actionActiveStates.RemoveAt(rowIndex);
                    // Clear DataGridView2 if the deleted row is selected
                    if (commandGridView.SelectedRows.Count > 0 && commandGridView.SelectedRows[0].Index == rowIndex)
                    {
                        propertyGridView.Rows.Clear();
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error while deleting row: {ex.Message}");
            }
        }

        private void dataGridView1_CellBeginEdit(object sender, DataGridViewCellCancelEventArgs e)
        {
            var comboBoxCell = propertyGridView[e.ColumnIndex, e.RowIndex] as DataGridViewComboBoxCell;

            if (comboBoxCell != null)
            {
                // Set a default value if it's null
                comboBoxCell.Value = comboBoxCell.Items[0]; // Or set it to a meaningful default value
            }
        }


        private bool checkIfAnyErrors()
        {
            foreach (DataGridViewRow row in commandGridView.Rows)
            {
                // Check if the row already has an error
                if (!string.IsNullOrWhiteSpace(row.ErrorText) && row.Cells[0].Value is bool cellValue && cellValue)
                {
                    return true; // An error exists
                }
            }

            return false; // No errors found
        }

        private async void runOnceButton_Click(object sender, EventArgs e)
        {
            if (isRunning)
            {
                // Stop execution
                cancellationTokenSource?.Cancel();
                runOnceButton.Text = "Run Once";
                repeatCountButton.Enabled = true;
                repeatDurationButton.Enabled = true;
                isRunning = false;
                UpdateScreenControl("");
                return;
            }

            // Start execution
            isRunning = true;
            runOnceButton.Text = "Stop";
            repeatCountButton.Enabled = false;
            repeatDurationButton.Enabled = false;
            cancellationTokenSource = new CancellationTokenSource();

            try
            {
                var isAnyError = checkIfAnyErrors();
                if (isAnyError)
                {
                    MessageBox.Show("Please check the rows with errors and fix it.", "Validation Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    runOnceButton.Text = "Run Once";
                    repeatCountButton.Enabled = true;
                    repeatDurationButton.Enabled = true;
                    isRunning = false;
                    UpdateScreenControl("");
                    return;
                }
                GoogleAnalytics.SendEvent("RunOnce_TestRunner");
                string timestamp = DateTime.Now.ToString("dd-MMM-yyyy_hh.mm.ss_tt");
                string filePath = Path.Combine(reportsFolderPath, $"TestRunner_{selectedDeviceName}_{timestamp}.html");
                htmlReportPath = filePath;
                CreateHtmlReport("1 run");
                await performActions(cancellationTokenSource.Token);
                Common.ShowNotification("Test Runner", "Execution completed.");
                FinalizeHtmlReport();
            }
            catch (OperationCanceledException)
            {
                MessageBox.Show("Execution stopped.", "Stopped", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            finally
            {
                runOnceButton.Text = "Run Once";
                repeatCountButton.Enabled = true;
                repeatDurationButton.Enabled = true;
                isRunning = false;
                UpdateScreenControl("");
            }
        }

        bool erroShown = false;
        private async void repeatButton_Click(object sender, EventArgs e)
        {
            if (isRunning)
            {
                // Stop execution
                cancellationTokenSource?.Cancel();
                repeatCountButton.Text = "Repeat Count";
                runOnceButton.Enabled = true;
                repeatDurationButton.Enabled = true;
                isRunning = false;
                UpdateScreenControl("");
                return;
            }

            // Start execution
            isRunning = true;
            repeatCountButton.Text = "Stop";
            runOnceButton.Enabled = false;
            repeatDurationButton.Enabled = false;
            cancellationTokenSource = new CancellationTokenSource();

            try
            {
                var isAnyError = checkIfAnyErrors();
                if (isAnyError)
                {
                    MessageBox.Show("Please check the rows with errors and fix it.", "Validation Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    repeatCountButton.Text = "Repeat Count";
                    runOnceButton.Enabled = true;
                    repeatDurationButton.Enabled = true;
                    isRunning = false;
                    UpdateScreenControl("");
                    return;
                }
                string input = Microsoft.VisualBasic.Interaction.InputBox("Enter the number of repetitions:", "Repeat Action", "1");
                if (string.IsNullOrEmpty(input)) // Handle Cancel or empty input
                {
                    // User clicked "Cancel" or left the input empty, simply exit the method
                    return;
                }

                if (int.TryParse(input, out int repetitions))
                {
                    if (repetitions <= 0)
                    {
                        MessageBox.Show("Please enter a valid number.", "Invalid Input", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    else
                    {
                        if (screenshotCheckBox.Checked)
                        {
                            var activeActionCount = actionActiveStates.Count(isActive => isActive);
                            var screenshotCount = activeActionCount * repetitions;
                            var result = MessageBox.Show("Take Screenshot after every step is enabled. So, this execution will take totally " + screenshotCount + " screenshots. Do you want to keep it enabled and continue?", "Take Screenshot after every step", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                            if (result == DialogResult.No)
                            {
                                return;
                            }
                        }
                        GoogleAnalytics.SendEvent("Repeat_TestRunner", repetitions.ToString());
                        string timestamp = DateTime.Now.ToString("dd-MMM-yyyy_hh.mm.ss_tt");
                        string filePath = Path.Combine(reportsFolderPath, $"TestRunner_{selectedDeviceName}_{timestamp}.html");
                        htmlReportPath = filePath;
                        CreateHtmlReport(repetitions.ToString() + " runs");
                        repeatCountLabel.Text = $"0/{repetitions}";
                        for (int i = 1; i <= repetitions; i++)
                        {
                            if (!erroShown)
                            {
                                await performActions(cancellationTokenSource.Token);
                                repeatCountLabel.Text = $"{i}/{repetitions}";
                            }
                        }
                        Common.ShowNotification("Test Runner", "Execution completed.");
                        erroShown = false;
                        FinalizeHtmlReport();
                    }
                }
            }
            catch (OperationCanceledException)
            {
                MessageBox.Show("Execution stopped.", "Stopped", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            finally
            {
                repeatCountButton.Text = "Repeat Count";
                runOnceButton.Enabled = true;
                repeatDurationButton.Enabled = true;
                isRunning = false;
                UpdateScreenControl("");
            }
        }

        HashSet<int> usedRandomNumbers = new HashSet<int>(); // Track used random numbers
        private async Task performActions(CancellationToken cancellationToken)
        {
            await Task.Run(async () =>
            {
                string sessionId = string.Empty;
                Random random = new Random(); // Random number generator

                for (int i = 0; i < actionData.Count; i++)
                {
                    if (!actionActiveStates[i]) continue; // Skip inactive actions

                    var action = actionData[i];
                    string actionType = action.Item1;
                    Dictionary<string, string> properties = action.Item2;

                    if (actionType == "Set Device")
                    {
                        selectedUDID = commandGridView.Rows[i].Tag as string; // Get UDID from the current "Set Device" row
                        selectedDeviceName = GetDeviceNameByUdid(selectedUDID);
                        //Text = "Test Runner - " + selectedDeviceName;
                        if (deviceUDIDToOsTypeMap.ContainsKey(selectedUDID))
                        {
                            string osType = deviceUDIDToOsTypeMap[selectedUDID];
                            isAndroid = osType.Equals("Android", StringComparison.OrdinalIgnoreCase);
                        }
                        if (ScreenControl.devicePorts.ContainsKey(selectedUDID))
                        {
                            port = ScreenControl.devicePorts[selectedUDID].Item2;
                            URL = "http://127.0.0.1:" + port;
                            if (isAndroid)
                            {
                                sessionId = AndroidAPIMethods.GetSessionID(port);
                            }
                            else
                            {
                                sessionId = iOSAPIMethods.GetWDASessionID(URL);
                            }
                            if (string.IsNullOrEmpty(sessionId) || string.IsNullOrWhiteSpace(sessionId) || sessionId.Equals("nosession"))
                            {
                                erroShown = true;
                                MessageBox.Show("Please open the device " + selectedDeviceName + " from Main screen and then try running.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                return;
                            }
                        }
                        else
                        {
                            erroShown = true;
                            MessageBox.Show("Please open the device " + selectedDeviceName + " from Main screen and then try running.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                            return;
                        }
                    }

                    cancellationToken.ThrowIfCancellationRequested();
                    UpdateScreenControl("");
                    switch (actionType)
                    {
                        case "Click Element":
                            int clickTimeout = int.TryParse(properties["Wait For Element Visible (ms)"], out var clickParsedTimeout) ? clickParsedTimeout : 0;
                            string clickCommand = "Click " + properties["XPath"] + " | timeout:" + clickTimeout;
                            UpdateScreenControl(clickCommand);
                            await WaitUntilElementDisplayed(URL, sessionId, properties["XPath"], clickTimeout, cancellationToken);
                            string clickResponse;
                            if (isAndroid)
                            {
                                clickResponse = AndroidAPIMethods.ClickElement(selectedUDID, URL, sessionId, properties["XPath"]);
                            }
                            else
                            {
                                clickResponse = iOSAPIMethods.ClickElement(selectedUDID, URL, sessionId, properties["XPath"]);
                            }
                            AppendToHtmlReport(clickCommand, clickResponse);
                            break;

                        case "Click on coordinates":
                            int xCoord = int.Parse(properties["X"]); // Convert X to int
                            int yCoord = int.Parse(properties["Y"]); // Convert Y to int
                            string clickCoordCommand = $"Click at coordinates X={xCoord},Y={yCoord}";
                            UpdateScreenControl(clickCoordCommand);
                            string clickCoordResponse = "-";
                            if (isAndroid)
                            {
                                AndroidMethods.GetInstance().Tap(selectedUDID, xCoord, yCoord);
                            }
                            else
                            {
                                clickCoordResponse = iOSAPIMethods.Tap(URL, sessionId, xCoord, yCoord);
                            }
                            AppendToHtmlReport(clickCoordCommand, clickCoordResponse);
                            break;

                        case "Long press on coordinates":
                            int longPressX = int.Parse(properties["X"]);
                            int longPressY = int.Parse(properties["Y"]);
                            string longPressCommand = $"Long press at coordinates X={longPressX},Y={longPressY}";
                            UpdateScreenControl(longPressCommand);
                            string longPressResponse = "-";
                            if (isAndroid)
                            {
                                AndroidMethods.GetInstance().LongPress(selectedUDID, longPressX, longPressY);
                            }
                            else
                            {
                                longPressResponse = iOSAPIMethods.LongPress(URL, sessionId, longPressX, longPressY);
                            }
                            AppendToHtmlReport(longPressCommand, longPressResponse);
                            break;

                        case "Swipe on coordinates":
                        case "Drag and drop on coordinates":
                            int startX = int.Parse(properties["X"]);
                            int startY = int.Parse(properties["Y"]);
                            int endX = int.Parse(properties["End X"]);
                            int endY = int.Parse(properties["End Y"]);
                            bool isDrag = actionType == "Drag and drop on coordinates";
                            string moveCommand = $"{(isDrag ? "Drag and drop" : "Swipe")} from X={startX},Y={startY} to X={endX},Y={endY}";
                            UpdateScreenControl(moveCommand);
                            if (isAndroid)
                            {
                                if (isDrag)
                                {
                                    await AndroidAPIMethods.DragDrop(selectedUDID, sessionId, port, startX, startY, endX, endY);
                                }
                                else
                                {
                                    AndroidMethods.GetInstance().SwipeForScreenControl(selectedUDID, startX, startY, endX, endY, 300);
                                }
                            }
                            else
                            {
                                if (isDrag)
                                {
                                    iOSAPIMethods.DragDrop(URL, sessionId, startX, startY, endX, endY);
                                }
                                else
                                {
                                    iOSAPIMethods.Swipe(URL, sessionId, startX, startY, endX, endY, 300);
                                }
                            }
                            AppendToHtmlReport(moveCommand, "-");
                            break;

                        case "Send Text":
                            int sendTextTimeout = int.TryParse(properties["Wait For Element Visible (ms)"], out var sendTextParsedTimeout) ? sendTextParsedTimeout : 0;
                            string sendTextCommand = "Send Text " + properties["Text to Enter"] + " to " + properties["XPath"] + " | timeout:" + sendTextTimeout;
                            UpdateScreenControl(sendTextCommand);
                            string sendTextResponse;
                            await WaitUntilElementDisplayed(URL, sessionId, properties["XPath"], sendTextTimeout, cancellationToken);
                            if (isAndroid)
                            {
                                sendTextResponse = AndroidAPIMethods.SendText(selectedUDID, URL, sessionId, properties["XPath"], properties["Text to Enter"]);
                            }
                            else
                            {
                                sendTextResponse = iOSAPIMethods.SendText(selectedUDID, URL, sessionId, properties["XPath"], properties["Text to Enter"]);
                            }
                            AppendToHtmlReport(sendTextCommand, sendTextResponse);
                            break;

                        case "Send Text Without Element":
                            string sendTextWithoutElementCommand = "Send Text " + properties["Text to Enter"] + " to the clicked textbox";
                            UpdateScreenControl(sendTextWithoutElementCommand);
                            string sendTextWithoutElementResponse = "-";
                            if (isAndroid)
                            {
                                AndroidMethods.GetInstance().SendText(selectedUDID, properties["Text to Enter"]);
                            }
                            else
                            {
                                sendTextWithoutElementResponse = iOSAPIMethods.SendText(URL, sessionId, properties["Text to Enter"]);
                            }
                            AppendToHtmlReport(sendTextWithoutElementCommand, sendTextWithoutElementResponse);
                            break;

                        case "Send Text With Random Values":
                            string textType = properties["Text Type"];
                            string textToEnter;
                            int sendTextRandomValuesTimeout = int.TryParse(properties["Wait For Element Visible (ms)"], out var sendTextRandomParsedTimeout) ? sendTextRandomParsedTimeout : 0;
                            if (textType == "Random Number")
                            {
                                if (properties.TryGetValue("Number of digits/characters", out string numDigitsStr) && int.TryParse(numDigitsStr, out int numDigits))
                                {
                                    if (numDigits <= 0 || numDigits > 9)
                                    {
                                        MessageBox.Show("Number of digits must be between 1 and 9 in \"Send Text With Random Values\" row", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                        return;
                                    }

                                    int minValue = (int)Math.Pow(10, numDigits - 1);
                                    int maxValue = (int)Math.Pow(10, numDigits) - 1;

                                    textToEnter = random.Next(minValue, maxValue + 1).ToString();
                                }
                                else
                                {
                                    MessageBox.Show("Invalid number of digits for random number generation.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                    return;
                                }
                            }
                            else if (textType == "Random Alphabets")
                            {
                                if (properties.TryGetValue("Number of digits/characters", out string numCharsStr) && int.TryParse(numCharsStr, out int numChars))
                                {
                                    textToEnter = new string(Enumerable.Range(0, numChars).Select(_ => (char)random.Next('A', 'Z' + 1)).ToArray());
                                }
                                else
                                {
                                    MessageBox.Show("Invalid number of characters for random alphabet generation.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                    return;
                                }
                            }
                            else if (textType == "Random Alphanumeric")
                            {
                                if (properties.TryGetValue("Number of digits/characters", out string numCharsStr) && int.TryParse(numCharsStr, out int numChars))
                                {
                                    const string chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
                                    textToEnter = new string(Enumerable.Range(0, numChars).Select(_ => chars[random.Next(chars.Length)]).ToArray());
                                }
                                else
                                {
                                    MessageBox.Show("Invalid number of characters for random alphanumeric generation.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                    return;
                                }
                            }
                            else
                            {
                                textToEnter = properties["Text to Enter"];
                            }
                            string sendTextRandomValuesCommand = "Send Random Text to " + properties["XPath"] + " | timeout:" + sendTextRandomValuesTimeout;
                            string sendTextRandomValuesResponse;
                            UpdateScreenControl(sendTextRandomValuesCommand);
                            await WaitUntilElementDisplayed(URL, sessionId, properties["XPath"], sendTextRandomValuesTimeout, cancellationToken);
                            if (isAndroid)
                            {
                                sendTextRandomValuesResponse = AndroidAPIMethods.SendText(selectedUDID, URL, sessionId, properties["XPath"], textToEnter);
                            }
                            else
                            {
                                sendTextRandomValuesResponse = iOSAPIMethods.SendText(selectedUDID, URL, sessionId, properties["XPath"], textToEnter);
                            }
                            AppendToHtmlReport(sendTextRandomValuesCommand, sendTextRandomValuesResponse);
                            break;

                        case "Set Device":
                            string SetDeviceCommand = "Set Device - " + properties["Device Name"];
                            UpdateScreenControl(SetDeviceCommand);
                            if (deviceNameToUdidMap.ContainsKey(properties["Device Name"]))
                            {
                                selectedUDID = deviceNameToUdidMap[properties["Device Name"]]; // Update the selected UDID
                                // Update the OS type based on the selected device name
                                if (deviceNameToOsTypeMap.ContainsKey(properties["Device Name"]))
                                {
                                    string osType = deviceNameToOsTypeMap[properties["Device Name"]];
                                    isAndroid = osType.Equals("Android", StringComparison.OrdinalIgnoreCase);
                                }
                            }
                            AppendToHtmlReport(SetDeviceCommand, "OK");
                            break;

                        case "Wait for element visible":
                            int visibleTimeout = int.TryParse(properties["Timeout (ms)"], out var visibleParsedTimeout) ? visibleParsedTimeout : 0;
                            string waitForElementVisibleCommand = "Wait for element visible - " + properties["XPath"] + " - " + visibleTimeout;
                            UpdateScreenControl(waitForElementVisibleCommand);
                            bool waitForElementVisibleResult = await WaitUntilElementDisplayed(URL, sessionId, properties["XPath"], visibleTimeout, cancellationToken);
                            AppendToHtmlReport(waitForElementVisibleCommand, waitForElementVisibleResult.ToString());
                            break;

                        case "Wait for element to vanish":
                            int vanishTimeout = int.TryParse(properties["Timeout (ms)"], out var vanishParsedTimeout) ? vanishParsedTimeout : 0;
                            string waitForElementVanishCommand = "Wait for element to vanish - " + properties["XPath"] + " - " + vanishTimeout;
                            UpdateScreenControl(waitForElementVanishCommand);
                            bool waitForElementVanishResult = await WaitUntilElementVanished(URL, sessionId, properties["XPath"], vanishTimeout, cancellationToken);
                            AppendToHtmlReport(waitForElementVanishCommand, waitForElementVanishResult.ToString());
                            break;

                        case "Sleep":
                            string SleepCommand = "Sleep " + properties["Duration (ms)"] + " ms";
                            UpdateScreenControl(SleepCommand);
                            int duration = int.TryParse(properties["Duration (ms)"], out var parsedTimeout) ? parsedTimeout : 0;
                            await Task.Delay(duration, cancellationToken);
                            AppendToHtmlReport(SleepCommand, "-");
                            break;

                        case "Install App":
                            string InstallAppCommand = "Install App: " + properties["App Path"];
                            UpdateScreenControl(InstallAppCommand);
                            string appPath = properties["App Path"];
                            if (isAndroid)
                            {
                                AndroidMethods.GetInstance().InstallApp(selectedUDID, appPath); // not working
                            }
                            else
                            {
                                iOSAsyncMethods.GetInstance().InstallApp(selectedUDID, appPath);
                            }
                            AppendToHtmlReport(InstallAppCommand, "-");
                            break;

                        case "Launch App":
                            string LaunchAppCommand = "Launch App: " + properties["App BundleId(iOS)/Activity(Android)"];
                            UpdateScreenControl(LaunchAppCommand);
                            string LaunchAppResult = "-";
                            if (isAndroid)
                            {
                                AndroidMethods.GetInstance().LaunchApp(selectedUDID, properties["App BundleId(iOS)/Activity(Android)"]);
                            }
                            else
                            {
                                LaunchAppResult = iOSAPIMethods.LaunchApp(URL, sessionId, properties["App BundleId(iOS)/Activity(Android)"]);
                            }
                            AppendToHtmlReport(LaunchAppCommand, LaunchAppResult);
                            break;

                        case "Kill App":
                            string KillAppCommand = "Kill App: " + properties["App Package"];
                            UpdateScreenControl(KillAppCommand);
                            string KillAppResult = "-";
                            if (isAndroid)
                            {
                                AndroidMethods.GetInstance().KillApp(selectedUDID, properties["App Package"]);
                            }
                            else
                            {
                                KillAppResult = iOSAPIMethods.KillApp(URL, sessionId, properties["App Package"]);
                            }
                            AppendToHtmlReport(KillAppCommand, KillAppResult);
                            break;

                        case "Uninstall App":
                            string UninstallAppCommand = "Uninstall App: " + properties["App Package"];
                            UpdateScreenControl(UninstallAppCommand);
                            if (isAndroid)
                            {
                                AndroidMethods.GetInstance().UnInstallApp(selectedUDID, properties["App Package"]);
                            }
                            else
                            {
                                iOSMethods.GetInstance().UninstallApp(selectedUDID, properties["App Package"]);
                            }
                            AppendToHtmlReport(UninstallAppCommand, "-");
                            break;

                        case "Take Screenshot":
                            string timestamp = DateTime.Now.ToString("dd-MMM-yyyy_hh.mm.ss_tt");
                            string screenshotFilePath = Path.Combine(reportsFolderPath, $"Screenshot_{selectedDeviceName}_{timestamp}.png");
                            string TakeScreenshotCommand = "Take Screenshot";
                            UpdateScreenControl(TakeScreenshotCommand);
                            string TakeScreenshotStatusDescription = "-";
                            if (isAndroid)
                            {
                                AndroidMethods.GetInstance().TakeScreenshot(selectedUDID, screenshotFilePath);
                            }
                            else
                            {
                                TakeScreenshotStatusDescription = iOSAPIMethods.TakeScreenshot(URL, screenshotFilePath);
                            }
                            AppendToHtmlReport(TakeScreenshotCommand, TakeScreenshotStatusDescription, screenshotFilePath);
                            break;

                        case "Device Action":
                            string DeviceActionCommand = "Device Action: " + properties["Action"];
                            UpdateScreenControl(DeviceActionCommand);
                            string DeviceActionResult = "-";
                            if (isAndroid)
                            {
                                if (properties["Action"].Equals("Home"))
                                {
                                    AndroidMethods.GetInstance().GoToHome(selectedUDID);
                                }
                                else if (properties["Action"].Equals("Back"))
                                {
                                    AndroidMethods.GetInstance().Back(selectedUDID);
                                }
                            }
                            else
                            {
                                if (properties["Action"].Equals("Home"))
                                {
                                    DeviceActionResult = iOSAPIMethods.GoToHome(port);
                                }
                            }
                            AppendToHtmlReport(DeviceActionCommand, DeviceActionResult);
                            break;

                        default:
                            MessageBox.Show($"Unknown Command: {actionType}", "Unknown Command", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            break;
                    }
                    if (screenshotCheckBox.Checked)
                    {
                        string timestamp = DateTime.Now.ToString("dd-MMM-yyyy_hh.mm.ss_tt");
                        string screenshotFilePath = Path.Combine(reportsFolderPath, $"Screenshot_{selectedDeviceName}_{timestamp}.png");
                        string TakeScreenshotCommand = "Take Screenshot";
                        UpdateScreenControl(TakeScreenshotCommand);
                        string TakeScreenshotStatusDescription = "-";
                        if (isAndroid)
                        {
                            AndroidMethods.GetInstance().TakeScreenshot(selectedUDID, screenshotFilePath);
                        }
                        else
                        {
                            TakeScreenshotStatusDescription = iOSAPIMethods.TakeScreenshot(URL, screenshotFilePath);
                        }
                        AppendToHtmlReport(TakeScreenshotCommand, TakeScreenshotStatusDescription, screenshotFilePath);
                    }
                }
                UpdateScreenControl("");
            });
        }

        static string GetDeviceNameByUdid(string udid)
        {
            foreach (var kvp in deviceNameToUdidMap)
            {
                if (kvp.Value == udid)
                {
                    return kvp.Key;
                }
            }
            return ""; // Return null if UDID not found
        }

        public void UpdateScreenControl(string statusText)
        {
            try
            {
                if (currentExecution.InvokeRequired)
                {
                    currentExecution.Invoke(new Action(() => currentExecution.Text = statusText));
                }
                else
                {
                    currentExecution.Text = statusText;
                }
                if (ScreenControl.udidScreenControl.ContainsKey(selectedUDID))
                {
                    var screenControl = ScreenControl.udidScreenControl[selectedUDID];
                    screenControl.UpdateStatusLabel(screenControl, statusText);
                }
            }
            catch (Exception)
            {
            }
        }

        private string FormatActionText(int actionIndex)
        {
            var action = actionData[actionIndex];
            string actionType = action.Item1;
            Dictionary<string, string> properties = action.Item2;

            switch (actionType)
            {
                case "Send Text":
                    return $"Send text \"{properties["Text to Enter"]}\" to {properties["XPath"]} , timeout: {properties["Wait For Element Visible (ms)"]} ms.";
                case "Send Text With Random Values":
                    return $"Send \"{properties["Text Type"]}\" with \"{properties["Number of digits/characters"]}\" digits/characters to \"{properties["XPath"]}\" , timeout: {properties["Wait For Element Visible (ms)"]} ms.";
                case "Send Text Without Element":
                    return $"Send text \"{properties["Text to Enter"]}\" to the clicked textbox.";
                case "Click Element":
                    return $"Click element at {properties["XPath"]} , timeout: {properties["Wait For Element Visible (ms)"]} ms.";
                case "Click on coordinates":
                    return $"Click at coordinates X={properties["X"]},Y={properties["Y"]}";
                case "Long press on coordinates":
                    return $"Long press at coordinates X={properties["X"]},Y={properties["Y"]}";
                case "Swipe on coordinates":
                    return $"Swipe from X={properties["X"]},Y={properties["Y"]} to X={properties["End X"]},Y={properties["End Y"]}";
                case "Drag and drop on coordinates":
                    return $"Drag and drop from X={properties["X"]},Y={properties["Y"]} to X={properties["End X"]},Y={properties["End Y"]}";
                case "Set Device":
                    return $"Set device to {properties["Device Name"]}";
                case "Wait for element visible":
                    return $"Wait for element visible at {properties["XPath"]} for {properties["Timeout (ms)"]} ms";
                case "Wait for element to vanish":
                    return $"Wait for element to vanish at {properties["XPath"]} for {properties["Timeout (ms)"]} ms";
                case "Sleep":
                    return $"Sleep for {properties["Duration (ms)"]} milliseconds";
                case "Install App":
                    return $"Install app from {properties["App Path"]}";
                case "Launch App":
                    return $"Launch app with BundleId/Activity {properties["App BundleId(iOS)/Activity(Android)"]}";
                case "Kill App":
                    return $"Kill app with package {properties["App Package"]}";
                case "Uninstall App":
                    return $"Uninstall app with package {properties["App Package"]}";
                case "Take Screenshot":
                    return $"Take screenshot and attach it to report";
                case "Device Action":
                    return $"Perform device action: \"{properties["Action"]}\"";
                default:
                    return $"{actionType}: \"{properties["Action"]}\"";
            }
        }

        public async Task<bool> WaitUntilElementDisplayed(string url, string sessionId, string xPath, int timeout, CancellationToken cancellationToken)
        {
            Stopwatch stopwatch = new Stopwatch();
            stopwatch.Start();

            while (stopwatch.ElapsedMilliseconds < timeout)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (isAndroid)
                {
                    if (await Task.Run(() => AndroidAPIMethods.isElementDisplayed(url, sessionId, xPath)))
                    {
                        // Stop the loop if the API returns true
                        return true;
                    }
                }
                else
                {
                    if (await Task.Run(() => iOSAPIMethods.isElementDisplayed(url, sessionId, xPath)))
                    {
                        // Stop the loop if the API returns true
                        return true;
                    }
                }
                await Task.Delay(100); // 100 milliseconds
            }

            // Timeout reached, return false
            return false;
        }

        public async Task<bool> WaitUntilElementVanished(string url, string sessionId, string xPath, int timeout, CancellationToken cancellationToken)
        {
            Stopwatch stopwatch = new Stopwatch();
            stopwatch.Start();

            while (stopwatch.ElapsedMilliseconds < timeout)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (isAndroid)
                {
                    if (!await Task.Run(() => AndroidAPIMethods.isElementDisplayed(url, sessionId, xPath)))
                    {
                        return true;
                    }
                }
                else
                {
                    if (!await Task.Run(() => iOSAPIMethods.isElementDisplayed(url, sessionId, xPath)))
                    {
                        return true;
                    }
                }
                await Task.Delay(100); // 100 milliseconds
            }

            // Timeout reached, return false
            return false;
        }

        private void loadButton_Click(object sender, EventArgs e)
        {
            OpenFileDialog openFileDialog = new OpenFileDialog();
            openFileDialog.Title = "Select .json File";
            openFileDialog.Filter = "Json Files (*.json)|*.json";
            if (openFileDialog.ShowDialog() == DialogResult.OK)
            {
                string filePath = openFileDialog.FileName;
                LoadScriptFromFile(filePath);
            }
            GoogleAnalytics.SendEvent("Load Script");
        }

        public void LoadScriptFromFile(string filePath)
        {
            try
            {
                // Read the JSON data from the specified file
                string jsonData = File.ReadAllText(filePath);

                // Deserialize the JSON data back into the actionData list
                actionData = JsonConvert.DeserializeObject<List<Tuple<string, Dictionary<string, string>>>>(jsonData);

                // Refresh the DataGridView with the loaded data
                commandGridView.Rows.Clear();
                actionActiveStates.Clear();

                foreach (var action in actionData)
                {
                    int rowIndex = commandGridView.Rows.Add(); // Add a new row
                    commandGridView.Rows[rowIndex].Cells[1].Value = action.Item1; // Set the value in column 1
                    commandGridView.Rows[rowIndex].Cells[0].Value = true;
                    actionActiveStates.Add(true);

                    if (action.Item1 == "Set Device" && action.Item2.ContainsKey("Device Name"))
                    {
                        string deviceName = action.Item2["Device Name"];
                        // Check if the device name exists in current device list
                        if (deviceNameToUdidMap.ContainsKey(deviceName))
                        {
                            commandGridView.Rows[rowIndex].Tag = deviceNameToUdidMap[deviceName]; // Restore the UDID
                        }
                        else
                        {
                            // Device name doesn't exist, clear it from the data
                            action.Item2["Device Name"] = "";
                            commandGridView.Rows[rowIndex].Tag = null;
                        }
                    }

                    // Validate other dropdown values
                    if (action.Item1 == "Send Text With Random Values" && action.Item2.ContainsKey("Text Type"))
                    {
                        var validTextTypes = new List<string> { "Random Number", "Random Alphabets", "Random Alphanumeric" };
                        if (!validTextTypes.Contains(action.Item2["Text Type"]))
                        {
                            action.Item2["Text Type"] = validTextTypes.FirstOrDefault();
                        }
                    }

                    if (action.Item1 == "Device Action" && action.Item2.ContainsKey("Action"))
                    {
                        var validActions = new List<string> { "Home", "Back" };
                        if (!validActions.Contains(action.Item2["Action"]))
                        {
                            action.Item2["Action"] = validActions.FirstOrDefault();
                        }
                    }

                    // Update the action text
                    commandGridView.Rows[rowIndex].Cells[1].Value = FormatActionText(rowIndex);
                }
                scriptFilePath = filePath;

                // Show a message if any invalid values were found and corrected
                MessageBox.Show("Script loaded successfully. Any invalid dropdown values have been reset to default values.",
                               "Script Loaded", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error loading script: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        private void saveButton_Click(object sender, EventArgs e)
        {
            try
            {
                if (string.IsNullOrEmpty(scriptFilePath))
                {
                    using (SaveFileDialog saveFileDialog = new SaveFileDialog())
                    {
                        saveFileDialog.Filter = "Json Files (*.json)|*.json";
                        saveFileDialog.Title = "Save Json File";

                        if (saveFileDialog.ShowDialog() == DialogResult.OK)
                        {
                            string filePath = saveFileDialog.FileName;
                            SaveScriptToFile(filePath);
                        }
                    }
                }
                else
                {
                    SaveScriptToFile(scriptFilePath);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Error saving report", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            GoogleAnalytics.SendEvent("Save Script");
        }

        public void SaveScriptToFile(string filePath)
        {
            try
            {
                // Serialize the actionData list to JSON
                string jsonData = JsonConvert.SerializeObject(actionData, Formatting.Indented);

                // Write the JSON data to the specified file
                File.WriteAllText(filePath, jsonData);
                scriptFilePath = filePath;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error saving script: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void TestRunner_Shown(object sender, EventArgs e)
        {
            comboBoxActions.SelectedItem = "Set Device";
            GoogleAnalytics.SendEvent("TestRunner_Shown");
        }


        private void commandGridView_MouseDown(object sender, MouseEventArgs e)
        {
            // Get the index of the row and column under the mouse
            var hitTestInfo = commandGridView.HitTest(e.X, e.Y);
            rowIndexFromMouseDown = hitTestInfo.RowIndex;
            int columnIndexFromMouseDown = hitTestInfo.ColumnIndex;

            // Ensure a valid row is clicked and the column is not the checkbox column (index 0)
            if (rowIndexFromMouseDown > 0 && columnIndexFromMouseDown != 0)
            {
                // Begin drag-and-drop operation
                commandGridView.DoDragDrop(commandGridView.Rows[rowIndexFromMouseDown], DragDropEffects.Move);
            }
        }

        private void commandGridView_DragOver(object sender, DragEventArgs e)
        {
            e.Effect = DragDropEffects.Move; // Allow the drag-and-drop operation
        }

        private void commandGridView_DragDrop(object sender, DragEventArgs e)
        {
            Point clientPoint = commandGridView.PointToClient(new Point(e.X, e.Y));
            int targetIndex = commandGridView.HitTest(clientPoint.X, clientPoint.Y).RowIndex;

            if (targetIndex >= 0 && rowIndexFromMouseDown >= 0 && rowIndexFromMouseDown != targetIndex)
            {
                // Move the row visually in the DataGridView
                DataGridViewRow rowToMove = commandGridView.Rows[rowIndexFromMouseDown];
                commandGridView.Rows.RemoveAt(rowIndexFromMouseDown);
                commandGridView.Rows.Insert(targetIndex, rowToMove);

                // Reorder the actionData and actionActiveStates lists
                var actionToMove = actionData[rowIndexFromMouseDown];
                actionData.RemoveAt(rowIndexFromMouseDown);
                actionData.Insert(targetIndex, actionToMove);

                var stateToMove = actionActiveStates[rowIndexFromMouseDown];
                actionActiveStates.RemoveAt(rowIndexFromMouseDown);
                actionActiveStates.Insert(targetIndex, stateToMove);

                // Re-select the moved row
                commandGridView.ClearSelection();
                commandGridView.Rows[targetIndex].Selected = true;
            }
            GoogleAnalytics.SendEvent("DragDropRows_TestRunner");
        }

        private void helpButton_Click(object sender, EventArgs e)
        {
            StringBuilder helpMessage = new StringBuilder();
            helpMessage.AppendLine("1. Adding Actions:");
            helpMessage.AppendLine("   - Select an action from the dropdown menu.");
            helpMessage.AppendLine("   - Fill in the required properties in the property grid.");
            helpMessage.AppendLine();
            helpMessage.AppendLine("2. Setting a Device:");
            helpMessage.AppendLine("   - Choose 'Set Device' from the actions.");
            helpMessage.AppendLine("   - Select a device name from the dropdown.");
            helpMessage.AppendLine();
            helpMessage.AppendLine("3. Saving and Loading Scripts:");
            helpMessage.AppendLine("   - Use the 'Save' button to save your actions to a JSON file.");
            helpMessage.AppendLine("   - Use the 'Load' button to load actions from a JSON file.");
            helpMessage.AppendLine();
            helpMessage.AppendLine("4. Running Actions:");
            helpMessage.AppendLine("   - Use 'Run Once' to execute the actions once.");
            helpMessage.AppendLine("   - Use 'Repeat' to execute the actions multiple times.");
            helpMessage.AppendLine();
            helpMessage.AppendLine("5. Reordering Actions:");
            helpMessage.AppendLine("   - Drag and drop actions to reorder them in the list.");
            helpMessage.AppendLine();
            helpMessage.AppendLine("6. Deleting Rows:");
            helpMessage.AppendLine("   - Select a row in the action list.");
            helpMessage.AppendLine("   - Press the 'Delete' key to delete the row.");
            helpMessage.AppendLine("   - Note: The default row (first row) cannot be deleted.");

            MessageBox.Show(helpMessage.ToString(), "Help", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void TestRunner_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (isRunning)
            {
                // Show confirmation dialog
                var result = MessageBox.Show("A test is currently running. Do you want to stop the test and close the runner?",
                                             "Confirm Exit", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);

                if (result == DialogResult.Yes)
                {
                    UpdateScreenControl("");
                    // Stop the test and allow form to close
                    cancellationTokenSource?.Cancel();
                    isRunning = false; // Reset the running flag
                }
                else
                {
                    // Cancel the form closing
                    e.Cancel = true;
                }
            }
        }


        private void saveButton_MouseHover(object sender, EventArgs e)
        {
            filePathToolTip.SetToolTip(saveButton, scriptFilePath);
        }

        private void commandGridView_CellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            // Check if the changed cell is in the checkbox column
            if (e.ColumnIndex == 0 && e.RowIndex >= 0 && e.RowIndex < actionActiveStates.Count)
            {
                DataGridViewRow row = commandGridView.Rows[e.RowIndex];
                bool isChecked = Convert.ToBoolean(row.Cells[0].Value);

                // Update the active state
                actionActiveStates[e.RowIndex] = isChecked;
            }
        }

        private void CreateHtmlReport(string repetitions)
        {
            string htmlContent = $@"
                             <!DOCTYPE html>
                             <html>
                             <head>
                                 <title>Appium Wizard Test Runner Execution Report</title>
                                 <style>
                                     body {{ font-family: Arial, sans-serif; margin: 20px; }}
                                     table {{ border-collapse: collapse; width: 100%; }}
                                     th, td {{ border: 1px solid #ddd; padding: 8px; }}
                                     th {{ background-color: #f4f4f4; }}
                                     .success {{ color: green; }}
                                     .error {{ color: red; }}
                                     h1 {{ text-align: center; }}
                                 </style>
                             </head>
                             <body>
                                 <h1>Appium Wizard Test Runner Execution Report - {repetitions}</h1>
                                 <table>
                                     <thead>
                                         <tr>
                                             <th>Timestamp</th>
                                             <th>Command</th>
                                             <th>Status Description</th>
                                         </tr>
                                     </thead>
                                     <tbody>
                             ";

            File.WriteAllText(htmlReportPath, htmlContent);
        }

        private string HtmlEncode(string text)
        {
            if (string.IsNullOrEmpty(text))
                return text;

            return text
                .Replace("&", "&amp;")
                .Replace("<", "&lt;")
                .Replace(">", "&gt;")
                .Replace("\"", "&quot;")
                .Replace("'", "&#39;");
        }

        private void AppendToHtmlReport(string command, string output, string? screenshotPath = null)
        {
            string timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            string screenshotHtml = string.Empty;

            if (!string.IsNullOrEmpty(screenshotPath))
            {
                string relativePath = Path.GetFileName(screenshotPath);
                string encodedPath = HtmlEncode(relativePath);

                screenshotHtml = $@"<br><a href='{encodedPath}' target='_blank'><img src='{encodedPath}' alt='Screenshot' style='max-width: 300px; max-height: 300px;'/></a>";
            }

            string encodedCommand = HtmlEncode(command);
            string encodedOutput = HtmlEncode(output);

            string row = $@"
                    <tr>
                        <td>{timestamp}</td>
                        <td>{encodedCommand}</td>
                        <td>{encodedOutput}{screenshotHtml}</td>
                    </tr>
                ";

            File.AppendAllText(htmlReportPath, row);
        }

        private void FinalizeHtmlReport()
        {
            string closingTags = @"
                                </tbody>
                            </table>
                        </body>
                        </html>
                        ";
            File.AppendAllText(htmlReportPath, closingTags);
        }

        private void openReportButton_Click(object sender, EventArgs e)
        {
            try
            {
                if (string.IsNullOrEmpty(htmlReportPath))
                {
                    MessageBox.Show("Please run a test and try again.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                else
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = htmlReportPath,
                        UseShellExecute = true
                    });
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Error opening report", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            GoogleAnalytics.SendEvent("openReportButton_Click");
        }

        private void DropDownButton_Click(object sender, EventArgs e)
        {
            Point screenPoint = DropDownButton.PointToScreen(new Point(0, DropDownButton.Height));
            contextMenuStrip1.Show(screenPoint);
        }

        private void openReportFolderToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                if (!Directory.Exists(reportsFolderPath))
                {
                    Directory.CreateDirectory(reportsFolderPath);
                }
                Process.Start("explorer.exe", reportsFolderPath);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Error opening reports folder", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            GoogleAnalytics.SendEvent("openReportFolderToolStripMenuItem_Click");
        }

        private void saveAsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                using (SaveFileDialog saveFileDialog = new SaveFileDialog())
                {
                    saveFileDialog.Filter = "Json Files (*.json)|*.json";
                    saveFileDialog.Title = "Save Json File";

                    if (saveFileDialog.ShowDialog() == DialogResult.OK)
                    {
                        string filePath = saveFileDialog.FileName;
                        SaveScriptToFile(filePath);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Error saving report", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            GoogleAnalytics.SendEvent("saveAsToolStripMenuItem_Click");
        }

        private void button1_Click(object sender, EventArgs e)
        {
            Point screenPoint = saveDownButton.PointToScreen(new Point(0, saveDownButton.Height));
            contextMenuStrip2.Show(screenPoint);
        }

        private void newButton_Click(object sender, EventArgs e)
        {
            try
            {
                DialogResult newResult = MessageBox.Show("Do you want to open a new runner in this same window?\n\nYes - will close this runner and open a new one. Please make sure to save the script if you need in future.\n\nNo - Keeps this runner window open and opens a new runner in separate window.\n\n Cancel - Just close this confirmation popup.", "Confirmation", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (newResult == DialogResult.Yes)
                {
                    TestRunner testRunner = new TestRunner();
                    testRunner.Show();
                    this.Close();
                }
                else if (newResult == DialogResult.No)
                {
                    TestRunner testRunner = new TestRunner();
                    testRunner.Show();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Error opening new runner", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            GoogleAnalytics.SendEvent("newButton_Click");
        }


        private Dictionary<string, string> propertyDescriptions = new Dictionary<string, string>
            {
                { "XPath", "Provide the XPath of the element you want to interact with." },
                { "Wait For Element Visible (ms)", "Timeout in milliseconds to wait for the element to become visible." },
                { "Text to Enter", "The text to input into the specified element or to the selected textbox." },
                { "Text Type", "Specify the type of random text: Random Number, Random Alphabets, or Random Alphanumeric." },
                { "Number of digits/characters", "Specify the number of digits or characters for random text generation." },
                { "Device Name", "Select the device name from the dropdown list." },
                { "Timeout (ms)", "Timeout in milliseconds to wait for the element to become visible or vanish." },
                { "Duration (ms)", "Duration in milliseconds to pause execution." },
                { "App Path", "Provide the file path of the app to be installed. APK for android and IPA for iOS." },
                { "App BundleId(iOS)/Activity(Android)", "Provide the bundle ID for iOS app, Activity name for the Android app to be launched." },
                { "App Package", "Provide the package name of the app to be killed or uninstalled." },
                { "Action", "Specify the device action to perform.\n\nNote: Not all operations supported in all OS." },
                { "X", "Enter the X Coordinate for the click, long press or start of a swipe/drag" },
                { "Y", "Enter the Y Coordinate for the click, long press or start of a swipe/drag" },
                { "End X", "Enter the X Coordinate where the swipe/drag ends" },
                { "End Y", "Enter the Y Coordinate where the swipe/drag ends" }
            };

        private async void repeatDurationButton_Click(object sender, EventArgs e)
        {
            if (isRunning)
            {
                // Stop execution
                cancellationTokenSource?.Cancel();
                repeatDurationButton.Text = "Repeat Duration";
                runOnceButton.Enabled = true;
                repeatCountButton.Enabled = true;
                isRunning = false;
                UpdateScreenControl("");
                return;
            }

            // Start execution
            isRunning = true;
            repeatDurationButton.Text = "Stop";
            runOnceButton.Enabled = false;
            repeatCountButton.Enabled = false;
            cancellationTokenSource = new CancellationTokenSource();

            try
            {
                var isAnyError = checkIfAnyErrors();
                if (isAnyError)
                {
                    MessageBox.Show("Please check the rows with errors and fix it.", "Validation Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    repeatDurationButton.Text = "Repeat Duration";
                    runOnceButton.Enabled = true;
                    repeatCountButton.Enabled = true;
                    isRunning = false;
                    UpdateScreenControl("");
                    return;
                }

                // Ask user for duration in minutes (explicit)
                string input = Microsoft.VisualBasic.Interaction.InputBox(
                    "Enter duration to run in minutes (e.g. 60 for 1 hour):",
                    "Repeat Duration (minutes)",
                    "60");

                if (string.IsNullOrWhiteSpace(input))
                {
                    // User clicked Cancel or left input empty
                    repeatDurationButton.Text = "Repeat Duration";
                    runOnceButton.Enabled = true;
                    repeatCountButton.Enabled = true;
                    isRunning = false;
                    UpdateScreenControl("");
                    return;
                }

                // Parse minutes
                if (!double.TryParse(input.Trim(), out double minutes) || minutes <= 0)
                {
                    MessageBox.Show("Please enter a valid positive number of minutes.", "Invalid Input", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    repeatDurationButton.Text = "Repeat Duration";
                    runOnceButton.Enabled = true;
                    repeatCountButton.Enabled = true;
                    isRunning = false;
                    UpdateScreenControl("");
                    return;
                }

                TimeSpan duration = TimeSpan.FromMinutes(minutes);

                // If screenshots after every step are enabled, warn user (total screenshots unknown)
                if (screenshotCheckBox.Checked)
                {
                    var result = MessageBox.Show(
                        "Take Screenshot after every step is enabled. The total number of screenshots is unknown because execution runs for a duration. Do you want to keep it enabled and continue?",
                        "Take Screenshot after every step",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question);

                    if (result == DialogResult.No)
                    {
                        repeatDurationButton.Text = "Repeat Duration";
                        runOnceButton.Enabled = true;
                        repeatCountButton.Enabled = true;
                        isRunning = false;
                        UpdateScreenControl("");
                        return;
                    }
                }

                // Analytics (optional)
                GoogleAnalytics.SendEvent("Repeat_TestRunner_Duration_Minutes", minutes.ToString());

                string timestamp = DateTime.Now.ToString("dd-MMM-yyyy_hh.mm.ss_tt");
                string filePath = Path.Combine(reportsFolderPath, $"TestRunner_{selectedDeviceName}_{timestamp}.html");
                htmlReportPath = filePath;

                // Update CreateHtmlReport signature if needed; here we pass the duration for reporting
                CreateHtmlReport(minutes.ToString() + " minutes");

                // Run loop until duration reached or cancelled
                var sw = System.Diagnostics.Stopwatch.StartNew();
                int iteration = 0;
                repeatCountLabel.Text = $"0 / {duration:hh\\:mm\\:ss}";

                while (sw.Elapsed < duration)
                {
                    // Respect cancellation
                    cancellationTokenSource.Token.ThrowIfCancellationRequested();

                    if (!erroShown)
                    {
                        iteration++;
                        await performActions(cancellationTokenSource.Token);
                        // Update the label to show iteration count and elapsed time
                        repeatCountLabel.Text = $"{iteration} / {duration:hh\\:mm\\:ss} (Elapsed: {sw.Elapsed:hh\\:mm\\:ss})";
                    }

                    // Optional small delay to avoid tight loop if performActions returns immediately
                    // await Task.Delay(50, cancellationTokenSource.Token);
                }

                sw.Stop();

                Common.ShowNotification("Test Runner", "Execution completed.");
                erroShown = false;
                FinalizeHtmlReport();
            }
            catch (OperationCanceledException)
            {
                MessageBox.Show("Execution stopped.", "Stopped", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"An error occurred: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                repeatDurationButton.Text = "Repeat Duration";
                runOnceButton.Enabled = true;
                repeatCountButton.Enabled = true;
                isRunning = false;
                UpdateScreenControl("");
            }
        }
    }
}
