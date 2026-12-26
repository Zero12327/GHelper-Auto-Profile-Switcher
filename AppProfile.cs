using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace GHelperAutoProfileSwitcher
{
    public enum TargetMode
    {
        Silent,
        Balanced,
        Turbo
    }

    public enum SyncBehavior
    {
        OnStateChange,
        AlwaysEnforce
    }

    public enum RulePriorityMode
    {
        PerformanceOrder,
        ListOrder
    }

    public static class ProcessNameHelper
    {
        public static string Normalize(string? rawName)
        {
            if (string.IsNullOrWhiteSpace(rawName))
            {
                return string.Empty;
            }

            string trimmed = rawName.Trim().Trim('"');
            int lastSlash = trimmed.LastIndexOfAny(new[] { '\\', '/' });
            if (lastSlash >= 0 && lastSlash < trimmed.Length - 1)
            {
                trimmed = trimmed[(lastSlash + 1)..];
            }

            if (trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                trimmed = trimmed[..^4];
            }

            return trimmed.Trim();
        }
    }

    public class AppProfile : INotifyPropertyChanged
    {
        private string _processName = string.Empty;
        private TargetMode _mode = TargetMode.Turbo;
        private bool _isEnabled = true;

        public string ProcessName
        {
            get => _processName;
            set
            {
                if (!string.Equals(_processName, value, StringComparison.Ordinal))
                {
                    _processName = value;
                    OnPropertyChanged();
                }
            }
        }

        public TargetMode Mode
        {
            get => _mode;
            set
            {
                if (_mode != value)
                {
                    _mode = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool IsEnabled
        {
            get => _isEnabled;
            set
            {
                if (_isEnabled != value)
                {
                    _isEnabled = value;
                    OnPropertyChanged();
                }
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}