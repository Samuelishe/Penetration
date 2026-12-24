using UnityEngine;

namespace Penetration.Vehicle
{
    internal static class PlayerWindowFocus
    {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern System.IntPtr GetForegroundWindow();

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(System.IntPtr window, out uint processId);

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern uint GetCurrentProcessId();

        private static readonly uint ProcessId = GetCurrentProcessId();

        public static bool HasFocus
        {
            get
            {
                var window = GetForegroundWindow();
                return window != System.IntPtr.Zero
                    && GetWindowThreadProcessId(window, out var owner) != 0
                    && owner == ProcessId;
            }
        }
#else
        public static bool HasFocus => Application.isFocused;
#endif
    }
}
