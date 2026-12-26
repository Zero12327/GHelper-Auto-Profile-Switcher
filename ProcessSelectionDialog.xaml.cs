using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using MessageBox = System.Windows.MessageBox;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;

namespace GHelperAutoProfileSwitcher
{
    public partial class ProcessSelectionDialog : Window
    {
        private readonly HashSet<string> _existingProcesses;
        private List<ProcessInfo> _allProcesses = new List<ProcessInfo>();

        public string SelectedProcess { get; private set; } = string.Empty;
        public TargetMode SelectedMode { get; private set; } = TargetMode.Turbo;

        public ProcessSelectionDialog(HashSet<string> existingProcesses)
        {
            InitializeComponent();
            _existingProcesses = existingProcesses;

            ModeComboBox.ItemsSource = Enum.GetValues(typeof(TargetMode));
            ModeComboBox.SelectedItem = TargetMode.Turbo;
            ProcessListBox.DisplayMemberPath = "DisplayName";

            LoadRunningProcesses();
        }

        private void LoadRunningProcesses()
        {
            bool includeBackground = ShowBackgroundCheckBox.IsChecked == true;
            var list = new List<ProcessInfo>();
            Process[] processes = Process.GetProcesses();
            try
            {
                list = processes
                    .Where(p => !p.ProcessName.Equals("GHelper", StringComparison.OrdinalIgnoreCase)
                                && !p.ProcessName.Equals("GHelperAutoProfileSwitcher", StringComparison.OrdinalIgnoreCase)
                                && !_existingProcesses.Contains(p.ProcessName)
                                && (includeBackground || !string.IsNullOrEmpty(p.MainWindowTitle)))
                    .GroupBy(p => p.ProcessName, StringComparer.OrdinalIgnoreCase)
                    .Select(g =>
                    {
                        var withTitle = g.FirstOrDefault(x => !string.IsNullOrEmpty(x.MainWindowTitle));
                        var chosen = withTitle ?? g.First();
                        return new ProcessInfo
                        {
                            ProcessName = chosen.ProcessName,
                            WindowTitle = chosen.MainWindowTitle
                        };
                    })
                    .OrderBy(p => p.ProcessName, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            finally
            {
                foreach (var proc in processes)
                {
                    proc.Dispose();
                }
            }

            _allProcesses = list;
            ApplyFilter();
        }

        private void ApplyFilter()
        {
            string query = SearchTextBox.Text.Trim();
            if (string.IsNullOrEmpty(query))
            {
                ProcessListBox.ItemsSource = _allProcesses;
                return;
            }

            ProcessListBox.ItemsSource = _allProcesses
                .Where(p => p.ProcessName.Contains(query, StringComparison.OrdinalIgnoreCase)
                            || p.WindowTitle.Contains(query, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        private void ConfirmSelection()
        {
            string normalized = ProcessNameHelper.Normalize(ManualProcessTextBox.Text);
            if (string.IsNullOrEmpty(normalized) && ProcessListBox.SelectedItem is ProcessInfo info)
            {
                normalized = ProcessNameHelper.Normalize(info.ProcessName);
            }

            if (string.IsNullOrEmpty(normalized))
            {
                MessageBox.Show("Please select a process, enter a process name, or browse an .exe file.", "Missing Process", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (_existingProcesses.Contains(normalized))
            {
                MessageBox.Show($"\"{normalized}\" is already in the profile list.", "Duplicate Process", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            SelectedProcess = normalized;
            SelectedMode = ModeComboBox.SelectedItem is TargetMode mode ? mode : TargetMode.Turbo;
            DialogResult = true;
        }

        private void SearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            ApplyFilter();
        }

        private void ShowBackgroundCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (IsLoaded)
            {
                LoadRunningProcesses();
            }
        }

        private void Refresh_Click(object sender, RoutedEventArgs e)
        {
            LoadRunningProcesses();
        }

        private void ProcessListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ProcessListBox.SelectedItem is ProcessInfo info)
            {
                ManualProcessTextBox.Text = info.ProcessName;
            }
        }

        private void ProcessListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (ProcessListBox.SelectedItem is ProcessInfo info)
            {
                ManualProcessTextBox.Text = info.ProcessName;
                ConfirmSelection();
            }
        }

        private void BrowseExe_Click(object sender, RoutedEventArgs e)
        {
            var openFileDialog = new OpenFileDialog
            {
                Title = "Select Application Executable",
                Filter = "Executable Files (*.exe)|*.exe|All Files (*.*)|*.*",
                CheckFileExists = true
            };

            if (openFileDialog.ShowDialog(this) == true)
            {
                ManualProcessTextBox.Text = ProcessNameHelper.Normalize(openFileDialog.FileName);
            }
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            ConfirmSelection();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }

    public class ProcessInfo
    {
        public string ProcessName { get; set; } = string.Empty;
        public string WindowTitle { get; set; } = string.Empty;
        public string DisplayName => string.IsNullOrEmpty(WindowTitle)
            ? $"{ProcessName} (Background)"
            : $"{ProcessName} - {WindowTitle}";
    }
}