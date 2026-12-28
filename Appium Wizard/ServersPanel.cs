using NLog;
using System.ComponentModel;
using System.Net.NetworkInformation;

namespace Appium_Wizard
{
    /// <summary>
    /// Main screen panel listing the Appium servers with their port, status, and the devices in session with how long each session has been running.
    /// Server 1 is always listed, the others only once they have been started. The panel is as tall as its rows.
    /// </summary>
    [DesignerCategory("Code")]
    public class ServersPanel : Panel
    {
        private const int ServerCount = 5;
        private const int RefreshIntervalMs = 1000;
        private const int SessionCheckEveryTicks = 10;

        private enum ServerState { NotConfigured, Stopped, Starting, Running, Failed }

        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        private readonly Label title;
        private readonly ListView serverList;
        private readonly System.Windows.Forms.Timer refreshTimer;
        private int ticks;

        public ServersPanel()
        {
            title = new Label
            {
                Text = "Appium Servers",
                Dock = DockStyle.Top,
                AutoSize = true,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold)
            };

            serverList = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                MultiSelect = false,
                HideSelection = false,
                ShowItemToolTips = true
            };
            serverList.Columns.Add("Server");
            serverList.Columns.Add("Port");
            serverList.Columns.Add("Status");
            serverList.Columns.Add("Device in session");
            serverList.Resize += (s, e) => ResizeColumns();

            // Docked controls are laid out in reverse order, so the fill control is added first.
            Controls.Add(serverList);
            Controls.Add(title);

            refreshTimer = new System.Windows.Forms.Timer { Interval = RefreshIntervalMs };
            refreshTimer.Tick += RefreshTimer_Tick;
            refreshTimer.Start();
            RefreshServers();
        }

        private void ResizeColumns()
        {
            int width = serverList.ClientSize.Width;
            serverList.Columns[0].Width = width * 13 / 100;
            serverList.Columns[1].Width = width * 13 / 100;
            serverList.Columns[2].Width = width * 24 / 100;
            serverList.Columns[3].Width = width - serverList.Columns[0].Width - serverList.Columns[1].Width - serverList.Columns[2].Width;
        }

        private async void RefreshTimer_Tick(object? sender, EventArgs e)
        {
            try
            {
                if (++ticks % SessionCheckEveryTicks == 0)
                {
                    await RemoveEndedSessions();
                }
                RefreshServers();
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Servers panel refresh - exception");
            }
        }

        // Sessions that end without a DELETE request (e.g. command timeout) stay in the map, so ask the server.
        private static async Task RemoveEndedSessions()
        {
            foreach (var entry in AppiumServerSetup.latestSessionByUdid.ToArray())
            {
                if (await Common.IsAppiumSessionAlive(entry.Value.Port, entry.Value.SessionId) == false)
                {
                    AppiumServerSetup.latestSessionByUdid.TryRemove(entry);
                }
            }
        }

        private void RefreshServers()
        {
            try
            {
                var savedPorts = Database.QueryDataFromPortNumberTable();
                var listeningPorts = IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners()
                    .Select(endPoint => endPoint.Port).ToHashSet();

                int row = 0;
                for (int serverNumber = 1; serverNumber <= ServerCount; serverNumber++)
                {
                    int port;
                    ServerState state;
                    if (AppiumServerSetup.portServerNumberAndFilePath.TryGetValue(serverNumber, out var server))
                    {
                        port = server.Item1;
                        if (HasProcessExited(port))
                        {
                            state = ServerState.Failed;
                        }
                        else
                        {
                            state = listeningPorts.Contains(port) ? ServerState.Running : ServerState.Starting;
                        }
                    }
                    else if (serverNumber == 1)
                    {
                        savedPorts.TryGetValue("PortNumber1", out var savedPort);
                        int.TryParse(savedPort, out port);
                        state = port == 0 ? ServerState.NotConfigured : ServerState.Stopped;
                    }
                    else
                    {
                        serverList.Items.RemoveByKey(serverNumber.ToString());
                        continue;
                    }

                    ListViewItem item = serverList.Items[serverNumber.ToString()] ?? InsertRow(row, serverNumber);
                    row++;
                    string devices = state == ServerState.Running ? GetDevicesInSession(port) : "-";
                    SetText(item, 1, port == 0 ? "-" : port.ToString());
                    SetText(item, 2, StateText(state));
                    SetText(item, 3, devices);
                    item.ToolTipText = devices == "-" ? string.Empty : devices;
                }
                FitHeightToRows();
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Servers panel refresh - exception");
            }
        }

        private ListViewItem InsertRow(int index, int serverNumber)
        {
            var item = new ListViewItem(new[] { "#" + serverNumber, "-", "-", "-" }) { Name = serverNumber.ToString() };
            return serverList.Items.Insert(index, item);
        }

        // MaximumSize, set by the main screen, limits the height on small windows. The list scrolls then.
        private void FitHeightToRows()
        {
            if (!serverList.IsHandleCreated || serverList.Items.Count == 0) return;
            int borders = serverList.Height - serverList.ClientSize.Height;
            int height = title.Height + serverList.Items[serverList.Items.Count - 1].Bounds.Bottom + borders + 2;
            if (MaximumSize.Height > 0)
            {
                height = Math.Min(height, MaximumSize.Height);
            }
            if (Height != height)
            {
                Height = height;
            }
        }

        // Only update changed cells to avoid flicker.
        private static void SetText(ListViewItem item, int column, string text)
        {
            if (item.SubItems[column].Text != text)
            {
                item.SubItems[column].Text = text;
            }
        }

        private static string StateText(ServerState state)
        {
            return state switch
            {
                ServerState.Running => "\u25CF Running",
                ServerState.Starting => "\u25D0 Starting...",
                ServerState.Failed => "\u2715 Failed",
                ServerState.Stopped => "\u25CB Stopped",
                _ => "Not configured"
            };
        }

        private static bool HasProcessExited(int port)
        {
            try
            {
                return AppiumServerSetup.listOfProcess.TryGetValue(port, out var process) && process.Item1.HasExited;
            }
            catch (InvalidOperationException)
            {
                return true;
            }
        }

        private static string GetDevicesInSession(int port)
        {
            var names = AppiumServerSetup.latestSessionByUdid
                .Where(entry => entry.Value.Port == port)
                .Select(entry => (MainScreen.DeviceInfo.TryGetValue(entry.Key, out var device) ? device.Item1 : entry.Key) + SessionDuration(entry.Value.SessionId))
                .ToList();
            return names.Count == 0 ? "-" : string.Join(", ", names);
        }

        private static string SessionDuration(string sessionId)
        {
            if (!AppiumServerSetup.sessionStartTimes.TryGetValue(sessionId, out DateTime started)) return string.Empty;
            TimeSpan elapsed = DateTime.UtcNow - started;
            return elapsed.TotalHours >= 1 ? $" ({(int)elapsed.TotalHours}:{elapsed:mm\\:ss})" : $" ({elapsed:m\\:ss})";
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                refreshTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
