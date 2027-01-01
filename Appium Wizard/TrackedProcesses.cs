using System.Diagnostics;

namespace Appium_Wizard
{
    /// <summary>
    /// Processes started by Appium Wizard that have to be stopped when it closes.
    /// Windows reuses the ID of an exited process, so each ID is stored with its start time.
    /// Without that, closing the app can kill an unrelated process, such as a Chrome tab.
    /// </summary>
    public class TrackedProcesses
    {
        private readonly List<(int Id, DateTime StartTime)> processes = new List<(int Id, DateTime StartTime)>();

        public void Add(int processId)
        {
            try
            {
                using Process process = Process.GetProcessById(processId);
                if (!process.HasExited)
                {
                    lock (processes)
                    {
                        processes.Add((processId, process.StartTime));
                    }
                }
            }
            catch (Exception)
            {
                // The process has already exited, so there is nothing to stop later
            }
        }

        /// <summary>
        /// Stops one process, only if it is still the one that was added with this ID.
        /// </summary>
        public void Kill(int processId)
        {
            lock (processes)
            {
                foreach (var (id, startTime) in processes)
                {
                    if (id == processId)
                    {
                        KillIfSame(id, startTime);
                    }
                }
                processes.RemoveAll(p => p.Id == processId);
            }
        }

        public void KillAll()
        {
            lock (processes)
            {
                foreach (var (id, startTime) in processes)
                {
                    KillIfSame(id, startTime);
                }
                processes.Clear();
            }
        }

        private static void KillIfSame(int processId, DateTime startTime)
        {
            try
            {
                using Process process = Process.GetProcessById(processId);
                if (process.StartTime == startTime)
                {
                    process.Kill();
                }
            }
            catch (Exception)
            {
                // Already exited
            }
        }
    }
}
