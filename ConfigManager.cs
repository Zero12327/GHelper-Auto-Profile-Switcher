using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GHelperAutoProfileSwitcher
{
    public class AppConfig
    {
        public TargetMode DefaultMode { get; set; } = TargetMode.Balanced;
        public List<AppProfile> Profiles { get; set; } = new List<AppProfile>();

        // Mode switch delay settings
        public int SwitchInDelaySeconds { get; set; } = 3;
        public int SwitchBackDelaySeconds { get; set; } = 15;
        public bool ShowPendingSwitchStatus { get; set; } = true;

        // Sync and priority settings
        public SyncBehavior SyncBehavior { get; set; } = SyncBehavior.OnStateChange;
        public RulePriorityMode PriorityMode { get; set; } = RulePriorityMode.PerformanceOrder;

        // Power state awareness settings
        public bool EnablePowerAwareness { get; set; } = false;
        public TargetMode BatteryDefaultMode { get; set; } = TargetMode.Silent;
        public bool PreventTurboOnBattery { get; set; } = true;

        // Display and notification settings
        public bool ShowActiveMatch { get; set; } = true;
        public bool ShowFailureNotifications { get; set; } = true;

        public AppConfig CloneSettings()
        {
            return new AppConfig
            {
                DefaultMode = DefaultMode,
                SwitchInDelaySeconds = SwitchInDelaySeconds,
                SwitchBackDelaySeconds = SwitchBackDelaySeconds,
                ShowPendingSwitchStatus = ShowPendingSwitchStatus,
                SyncBehavior = SyncBehavior,
                PriorityMode = PriorityMode,
                EnablePowerAwareness = EnablePowerAwareness,
                BatteryDefaultMode = BatteryDefaultMode,
                PreventTurboOnBattery = PreventTurboOnBattery,
                ShowActiveMatch = ShowActiveMatch,
                ShowFailureNotifications = ShowFailureNotifications
            };
        }

        public void CopySettingsFrom(AppConfig source)
        {
            SwitchInDelaySeconds = Math.Clamp(source.SwitchInDelaySeconds, 0, 300);
            SwitchBackDelaySeconds = Math.Clamp(source.SwitchBackDelaySeconds, 0, 300);
            ShowPendingSwitchStatus = source.ShowPendingSwitchStatus;
            SyncBehavior = source.SyncBehavior;
            PriorityMode = source.PriorityMode;
            EnablePowerAwareness = source.EnablePowerAwareness;
            BatteryDefaultMode = source.BatteryDefaultMode;
            PreventTurboOnBattery = source.PreventTurboOnBattery;
            ShowActiveMatch = source.ShowActiveMatch;
            ShowFailureNotifications = source.ShowFailureNotifications;
        }
    }

    public static class ConfigManager
    {
        private static readonly string ConfigPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json");

        private static JsonSerializerOptions CreateSerializerOptions(bool writeIndented = false)
        {
            return new JsonSerializerOptions
            {
                WriteIndented = writeIndented,
                PropertyNameCaseInsensitive = true,
                Converters = { new JsonStringEnumConverter() }
            };
        }

        private static AppConfig Sanitize(AppConfig config)
        {
            config.SwitchInDelaySeconds = Math.Clamp(config.SwitchInDelaySeconds, 0, 300);
            config.SwitchBackDelaySeconds = Math.Clamp(config.SwitchBackDelaySeconds, 0, 300);

            var cleanProfiles = new List<AppProfile>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (config.Profiles != null)
            {
                foreach (var profile in config.Profiles)
                {
                    if (profile == null) continue;
                    string normalized = ProcessNameHelper.Normalize(profile.ProcessName);
                    if (string.IsNullOrEmpty(normalized) || !seen.Add(normalized))
                    {
                        continue;
                    }

                    cleanProfiles.Add(new AppProfile
                    {
                        ProcessName = normalized,
                        Mode = profile.Mode,
                        IsEnabled = profile.IsEnabled
                    });
                }
            }

            config.Profiles = cleanProfiles;
            return config;
        }

        public static AppConfig LoadConfig()
        {
            if (!File.Exists(ConfigPath))
            {
                return new AppConfig();
            }

            try
            {
                var json = File.ReadAllText(ConfigPath);
                var options = CreateSerializerOptions();

                try
                {
                    if (json.TrimStart().StartsWith("{"))
                    {
                        var loaded = JsonSerializer.Deserialize<AppConfig>(json, options) ?? new AppConfig();
                        return Sanitize(loaded);
                    }
                    else
                    {
                        var profiles = JsonSerializer.Deserialize<List<AppProfile>>(json, options) ?? new List<AppProfile>();
                        return Sanitize(new AppConfig { Profiles = profiles });
                    }
                }
                catch
                {
                    return new AppConfig();
                }
            }
            catch
            {
                return new AppConfig();
            }
        }

        public static void SaveConfig(AppConfig config)
        {
            try
            {
                Sanitize(config);
                var options = CreateSerializerOptions(writeIndented: true);
                var json = JsonSerializer.Serialize(config, options);

                string tempPath = ConfigPath + ".tmp";
                File.WriteAllText(tempPath, json);
                File.Move(tempPath, ConfigPath, overwrite: true);
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"Failed to save config: {ex.Message}");
            }
        }
    }
}
