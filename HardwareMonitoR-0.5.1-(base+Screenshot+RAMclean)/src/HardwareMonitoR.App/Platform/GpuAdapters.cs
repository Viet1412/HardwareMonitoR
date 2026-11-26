using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;

namespace HardwareMonitoR.App.Platform
{
    // Adapter names for the GPU lines that come from the Windows counters. The counters give an adapter only as a LUID,
    // which is new at every start; the graphics kernel API in gdi32.dll (D3DKMT) gives the name for each LUID. Read only:
    // nothing is changed on the system. API-UNVERIFIED: written from the documented structures (Microsoft Learn,
    // d3dkmthk.h); it could not be run in the build sandbox.
    internal static class GpuAdapters
    {
        private const int MaxPath = 260;
        private const uint AdapterRegistryInfo = 8;   // KMTQAITYPE_ADAPTERREGISTRYINFO

        [StructLayout(LayoutKind.Sequential)]
        private struct AdapterInfo   // D3DKMT_ADAPTERINFO
        {
            public uint Handle;
            public uint LuidLow;
            public int LuidHigh;
            public uint NumOfSources;
            public int PrecisePresentRegionsPreferred;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct EnumAdapters2   // D3DKMT_ENUMADAPTERS2
        {
            public uint NumAdapters;
            public IntPtr Adapters;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct QueryAdapterInfo   // D3DKMT_QUERYADAPTERINFO
        {
            public uint Handle;
            public uint Type;
            public IntPtr Data;
            public uint Size;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CloseAdapter   // D3DKMT_CLOSEADAPTER
        {
            public uint Handle;
        }

        [DllImport("gdi32.dll")]
        private static extern int D3DKMTEnumAdapters2(ref EnumAdapters2 args);

        [DllImport("gdi32.dll")]
        private static extern int D3DKMTQueryAdapterInfo(ref QueryAdapterInfo args);

        [DllImport("gdi32.dll")]
        private static extern int D3DKMTCloseAdapter(ref CloseAdapter args);

        // Adapter name by LUID text in the form the counters use ("0x00000000_0x0000E7B5": high part, low part).
        // Empty when Windows gives nothing; the caller then falls back to the LUID order.
        public static Dictionary<string, string> Names()
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var first = new EnumAdapters2 { NumAdapters = 0, Adapters = IntPtr.Zero };
                if (D3DKMTEnumAdapters2(ref first) != 0 || first.NumAdapters == 0 || first.NumAdapters > 64) return result;
                int step = Marshal.SizeOf<AdapterInfo>();
                int bytes = step * (int)first.NumAdapters;
                IntPtr array = Marshal.AllocHGlobal(bytes);
                try
                {
                    Marshal.Copy(new byte[bytes], 0, array, bytes);
                    var second = new EnumAdapters2 { NumAdapters = first.NumAdapters, Adapters = array };
                    if (D3DKMTEnumAdapters2(ref second) != 0) return result;
                    uint count = Math.Min(second.NumAdapters, first.NumAdapters);
                    for (int i = 0; i < count; i++)
                    {
                        AdapterInfo a = Marshal.PtrToStructure<AdapterInfo>(IntPtr.Add(array, i * step));
                        if (a.Handle == 0) continue;
                        try
                        {
                            string? name = QueryName(a.Handle);
                            if (!string.IsNullOrWhiteSpace(name))
                                result["0x" + a.LuidHigh.ToString("X8", CultureInfo.InvariantCulture) + "_0x" + a.LuidLow.ToString("X8", CultureInfo.InvariantCulture)] = name;
                        }
                        catch (Exception) { /* this adapter has no name; the others still count */ }
                        finally
                        {
                            var close = new CloseAdapter { Handle = a.Handle };
                            D3DKMTCloseAdapter(ref close);
                        }
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(array);
                }
            }
            catch (Exception)
            {
                result.Clear();   // gdi32 entry point missing or a call failed: no names
            }
            return result;
        }

        // D3DKMT_ADAPTERREGISTRYINFO is four WCHAR[MAX_PATH] arrays; the adapter name is the first.
        private static string? QueryName(uint handle)
        {
            int size = 4 * MaxPath * sizeof(char);
            IntPtr buffer = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.Copy(new byte[size], 0, buffer, size);
                var query = new QueryAdapterInfo { Handle = handle, Type = AdapterRegistryInfo, Data = buffer, Size = (uint)size };
                if (D3DKMTQueryAdapterInfo(ref query) != 0) return null;
                return Marshal.PtrToStringUni(buffer);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
    }
}
