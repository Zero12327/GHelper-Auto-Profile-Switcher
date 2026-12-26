using System;
using System.Collections.Generic;
using System.Linq;

namespace GHelperAutoProfileSwitcher
{
    public sealed class EvaluationResult
    {
        public TargetMode TargetMode { get; init; }
        public string? MatchedProcessName { get; init; }
        public TargetMode? MatchedRuleOriginalMode { get; init; }
        public bool IsCappedByBattery { get; init; }
        public bool IsOnBattery { get; init; }
        public bool UsedBatteryDefault { get; init; }

        public bool HasMatchedProfile => !string.IsNullOrEmpty(MatchedProcessName);

        public string RuleKey => HasMatchedProfile
            ? $"rule:{MatchedProcessName!.ToLowerInvariant()}"
            : (UsedBatteryDefault ? "default:battery" : "default:ac");

        public string ActiveMatchSummary
        {
            get
            {
                if (HasMatchedProfile)
                {
                    if (IsCappedByBattery && MatchedRuleOriginalMode.HasValue)
                    {
                        return $"{MatchedProcessName} ({MatchedRuleOriginalMode.Value} → {TargetMode} on Battery)";
                    }
                    return $"{MatchedProcessName} ({TargetMode})";
                }

                return UsedBatteryDefault
                    ? $"Default [Battery] ({TargetMode})"
                    : $"Default ({TargetMode})";
            }
        }
    }

    public static class ProfileEvaluator
    {
        public static int GetPerformanceRank(TargetMode mode)
        {
            return mode switch
            {
                TargetMode.Silent => 0,
                TargetMode.Balanced => 1,
                TargetMode.Turbo => 2,
                _ => 1
            };
        }

        public static EvaluationResult Evaluate(
            IEnumerable<AppProfile> profiles,
            HashSet<string> runningProcesses,
            AppConfig config,
            bool isOnBattery)
        {
            AppProfile? bestMatch = null;

            foreach (var profile in profiles)
            {
                if (!profile.IsEnabled || string.IsNullOrWhiteSpace(profile.ProcessName))
                {
                    continue;
                }

                if (!runningProcesses.Contains(profile.ProcessName))
                {
                    continue;
                }

                if (config.PriorityMode == RulePriorityMode.ListOrder)
                {
                    bestMatch = profile;
                    break;
                }

                if (bestMatch == null || GetPerformanceRank(profile.Mode) > GetPerformanceRank(bestMatch.Mode))
                {
                    bestMatch = profile;
                    if (bestMatch.Mode == TargetMode.Turbo)
                    {
                        break;
                    }
                }
            }

            if (bestMatch != null)
            {
                TargetMode effectiveMode = bestMatch.Mode;
                bool cappedByBattery = false;

                if (config.EnablePowerAwareness && isOnBattery && config.PreventTurboOnBattery && bestMatch.Mode == TargetMode.Turbo)
                {
                    effectiveMode = TargetMode.Balanced;
                    cappedByBattery = true;
                }

                return new EvaluationResult
                {
                    TargetMode = effectiveMode,
                    MatchedProcessName = bestMatch.ProcessName,
                    MatchedRuleOriginalMode = bestMatch.Mode,
                    IsCappedByBattery = cappedByBattery,
                    IsOnBattery = isOnBattery,
                    UsedBatteryDefault = false
                };
            }

            bool useBatteryDefault = config.EnablePowerAwareness && isOnBattery;
            TargetMode defaultTarget = useBatteryDefault ? config.BatteryDefaultMode : config.DefaultMode;

            return new EvaluationResult
            {
                TargetMode = defaultTarget,
                MatchedProcessName = null,
                MatchedRuleOriginalMode = null,
                IsCappedByBattery = false,
                IsOnBattery = isOnBattery,
                UsedBatteryDefault = useBatteryDefault
            };
        }

        public static int GetDelaySeconds(
            TargetMode currentMode,
            TargetMode targetMode,
            bool wasMatched,
            bool isMatched,
            AppConfig config)
        {
            if (isMatched && !wasMatched)
            {
                return Math.Max(0, config.SwitchInDelaySeconds);
            }

            if (!isMatched && wasMatched)
            {
                return Math.Max(0, config.SwitchBackDelaySeconds);
            }

            return GetPerformanceRank(targetMode) >= GetPerformanceRank(currentMode)
                ? Math.Max(0, config.SwitchInDelaySeconds)
                : Math.Max(0, config.SwitchBackDelaySeconds);
        }
    }
}
