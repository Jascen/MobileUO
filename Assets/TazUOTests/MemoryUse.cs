using System.Runtime.InteropServices;

namespace MobileUO.TazUOTests
{
    /// <summary>The app's memory as iOS counts it against the limit at which it closes apps.</summary>
    internal static class MemoryUse
    {
#if UNITY_IOS && !UNITY_EDITOR
        private const int TaskVmInfo = 22;
        private const int PhysicalFootprint = 18; // position of phys_footprint in task_vm_info, in 8-byte steps

        [DllImport("__Internal")] private static extern uint mach_task_self();
        [DllImport("__Internal")] private static extern int task_info(uint task, int flavor, [In, Out] ulong[] info, ref uint count);

        public static string Describe()
        {
            var info = new ulong[64];
            uint count = (uint)info.Length * 2; // counted in 4-byte steps

            return task_info(mach_task_self(), TaskVmInfo, info, ref count) == 0
                ? $", memory {info[PhysicalFootprint] / 1048576} MB"
                : ", memory unknown";
        }
#else
        public static string Describe() => "";
#endif
    }
}
