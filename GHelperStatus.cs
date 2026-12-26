using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Text.Json;

namespace GHelperAutoProfileSwitcher
{
    public readonly record struct GHelperModeInfo(
        TargetMode? Mode,
        bool IsCustomMode,
        int? RawModeValue,
        bool ConfigFound);

    public static class GHelperStatus
    {
        private static readonly object CacheLock = new object();
        private static string? _cachedConfigPath;

        private static string? FindConfigPath()
        {
            lock (CacheLock)
            {
                if (!string.IsNullOrEmpty(_cachedConfigPath) && File.Exists(_cachedConfigPath))
                {
                    return _cachedConfigPath;
                }
                _cachedConfigPath = null;
            }

            string appDataPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "GHelper",
                "config.json");

            if (File.Exists(appDataPath))
            {
                lock (CacheLock)
                {
                    _cachedConfigPath = appDataPath;
                }
                return appDataPath;
            }

            // Fallback for portable G-Helper installations
            Process[] processes = Process.GetProcessesByName("GHelper");
            try
            {
                foreach (var proc in processes)
                {
                    try
                    {
                        string? exePath = proc.MainModule?.FileName;
                        if (!string.IsNullOrEmpty(exePath))
                        {
                            string? dir = Path.GetDirectoryName(exePath);
                            if (!string.IsNullOrEmpty(dir))
                            {
                                string portablePath = Path.Combine(dir, "config.json");
                                if (File.Exists(portablePath))
                                {
                                    lock (CacheLock)
                                    {
                                        _cachedConfigPath = portablePath;
                                    }
                                    return portablePath;
                                }
                            }
                        }
                    }
                    catch
                    {
                        // Ignore access denied or exited process errors
                    }
                }
            }
            finally
            {
                foreach (var proc in processes)
                {
                    proc.Dispose();
                }
            }

            return null;
        }

        public static void InvalidateCache()
        {
            lock (CacheLock)
            {
                _cachedConfigPath = null;
            }
        }

        public static bool IsGHelperRunning(HashSet<string>? runningProcesses = null)
        {
            if (runningProcesses != null)
            {
                return runningProcesses.Contains("GHelper");
            }

            Process[] processes = Process.GetProcessesByName("GHelper");
            try
            {
                return processes.Length > 0;
            }
            finally
            {
                foreach (var proc in processes)
                {
                    proc.Dispose();
                }
            }
        }

        public static bool IsCurrentProcessElevated()
        {
            try
            {
                using var identity = WindowsIdentity.GetCurrent();
                var principal = new WindowsPrincipal(identity);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }

        public static bool IsLikelyElevationMismatch()
        {
            if (IsCurrentProcessElevated())
            {
                return false;
            }

            Process[] processes = Process.GetProcessesByName("GHelper");
            try
            {
                foreach (var proc in processes)
                {
                    try
                    {
                        _ = proc.MainModule;
                    }
                    catch (Win32Exception ex) when (ex.NativeErrorCode == 5)
                    {
                        // Access denied when reading MainModule typically indicates G-Helper is elevated
                        return true;
                    }
                    catch
                    {
                        // Ignore transient errors
                    }
                }
            }
            finally
            {
                foreach (var proc in processes)
                {
                    proc.Dispose();
                }
            }

            return false;
        }

        public static GHelperModeInfo GetCurrentModeInfo()
        {
            try
            {
                string? configPath = FindConfigPath();
                if (string.IsNullOrEmpty(configPath))
                {
                    return new GHelperModeInfo(null, false, null, false);
                }

                using var stream = new FileStream(configPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var doc = JsonDocument.Parse(stream);

                if (doc.RootElement.TryGetProperty("performance_mode", out JsonElement modeElement) &&
                    modeElement.TryGetInt32(out int modeValue))
                {
                    return modeValue switch
                    {
                        0 => new GHelperModeInfo(TargetMode.Balanced, false, modeValue, true),
                        1 => new GHelperModeInfo(TargetMode.Turbo, false, modeValue, true),
                        2 => new GHelperModeInfo(TargetMode.Silent, false, modeValue, true),
                        >= 3 => new GHelperModeInfo(null, true, modeValue, true),
                        _ => new GHelperModeInfo(null, false, modeValue, true)
                    };
                }

                return new GHelperModeInfo(null, false, null, true);
            }
            catch
            {
                // Config may be mid-write or inaccessible; caller treats null as unknown
                return new GHelperModeInfo(null, false, null, false);
            }
        }

        public static TargetMode? GetCurrentMode()
        {
            return GetCurrentModeInfo().Mode;
        }
    }
}
