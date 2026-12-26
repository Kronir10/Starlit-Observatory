// Starlit Observatory - the temperature of an Nvidia graphics card, from the library that comes with Nvidia's driver. No admin rights needed, and it only reads.
using System;
using System.Runtime.InteropServices;

namespace Observatory
{
    public class Heat : IDisposable
    {
        [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlInit_v2();
        [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlShutdown();
        [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr card);
        [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetTemperature(IntPtr card, int sensor, out uint degrees);

        IntPtr card; bool ready, never; DateTime next;
        // Degrees Celsius, or NaN without an Nvidia card. Only asked for while it is shown, so a laptop's second card can go to sleep.
        public double Now()
        {
            if (never) return double.NaN;
            try
            {
                if (!ready) { if (DateTime.UtcNow < next) return double.NaN; next = DateTime.UtcNow.AddMinutes(1); if (nvmlInit_v2() != 0) return double.NaN; ready = true; if (nvmlDeviceGetHandleByIndex_v2(0, out card) != 0) { Dispose(); return double.NaN; } }
                uint d; if (nvmlDeviceGetTemperature(card, 0, out d) == 0) return d > 0 && d < 150 ? d : double.NaN; Dispose(); return double.NaN;        // the driver was updated or restarted: start over in a minute
            }
            catch (DllNotFoundException) { never = true; } catch (EntryPointNotFoundException) { never = true; } catch (BadImageFormatException) { never = true; } return double.NaN;
        }
        public void Dispose() { if (ready) { ready = false; nvmlShutdown(); } }
    }
}
