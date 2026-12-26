using System;
using System.Windows;
using System.Windows.Controls;
using MessageBox = System.Windows.MessageBox;

namespace GHelperAutoProfileSwitcher
{
    public partial class SettingsWindow : Window
    {
        public AppConfig ResultConfig { get; private set; }

        public SettingsWindow(AppConfig currentConfig)
        {
            InitializeComponent();
            ResultConfig = currentConfig.CloneSettings();

            BatteryDefaultModeComboBox.ItemsSource = Enum.GetValues(typeof(TargetMode));
            PopulateControls(ResultConfig);
        }

        private void PopulateControls(AppConfig config)
        {
            SwitchInDelayTextBox.Text = config.SwitchInDelaySeconds.ToString();
            SwitchBackDelayTextBox.Text = config.SwitchBackDelaySeconds.ToString();
            ShowPendingSwitchStatusCheckBox.IsChecked = config.ShowPendingSwitchStatus;

            SelectComboByTag(SyncBehaviorComboBox, config.SyncBehavior.ToString());
            SelectComboByTag(PriorityModeComboBox, config.PriorityMode.ToString());

            EnablePowerAwarenessCheckBox.IsChecked = config.EnablePowerAwareness;
            BatteryDefaultModeComboBox.SelectedItem = config.BatteryDefaultMode;
            PreventTurboOnBatteryCheckBox.IsChecked = config.PreventTurboOnBattery;
            BatterySettingsPanel.IsEnabled = config.EnablePowerAwareness;

            ShowActiveMatchCheckBox.IsChecked = config.ShowActiveMatch;
            ShowFailureNotificationsCheckBox.IsChecked = config.ShowFailureNotifications;
        }

        private static void SelectComboByTag(System.Windows.Controls.ComboBox comboBox, string tagValue)
        {
            foreach (object item in comboBox.Items)
            {
                if (item is ComboBoxItem cbi &&
                    string.Equals(cbi.Tag?.ToString(), tagValue, StringComparison.OrdinalIgnoreCase))
                {
                    comboBox.SelectedItem = cbi;
                    return;
                }
            }

            if (comboBox.Items.Count > 0)
            {
                comboBox.SelectedIndex = 0;
            }
        }

        private void EnablePowerAwarenessCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (BatterySettingsPanel != null)
            {
                BatterySettingsPanel.IsEnabled = EnablePowerAwarenessCheckBox.IsChecked == true;
            }
        }

        private void ResetDefaults_Click(object sender, RoutedEventArgs e)
        {
            PopulateControls(new AppConfig());
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            if (!int.TryParse(SwitchInDelayTextBox.Text.Trim(), out int switchInDelay) || switchInDelay < 0 || switchInDelay > 300)
            {
                MessageBox.Show("Switch-in delay must be a whole number between 0 and 300 seconds.", "Invalid Value", MessageBoxButton.OK, MessageBoxImage.Warning);
                SwitchInDelayTextBox.Focus();
                return;
            }

            if (!int.TryParse(SwitchBackDelayTextBox.Text.Trim(), out int switchBackDelay) || switchBackDelay < 0 || switchBackDelay > 300)
            {
                MessageBox.Show("Switch-back delay must be a whole number between 0 and 300 seconds.", "Invalid Value", MessageBoxButton.OK, MessageBoxImage.Warning);
                SwitchBackDelayTextBox.Focus();
                return;
            }

            SyncBehavior syncBehavior = SyncBehavior.OnStateChange;
            if (SyncBehaviorComboBox.SelectedItem is ComboBoxItem syncItem &&
                Enum.TryParse(syncItem.Tag?.ToString(), out SyncBehavior parsedSync))
            {
                syncBehavior = parsedSync;
            }

            RulePriorityMode priorityMode = RulePriorityMode.PerformanceOrder;
            if (PriorityModeComboBox.SelectedItem is ComboBoxItem priorityItem &&
                Enum.TryParse(priorityItem.Tag?.ToString(), out RulePriorityMode parsedPriority))
            {
                priorityMode = parsedPriority;
            }

            ResultConfig.SwitchInDelaySeconds = switchInDelay;
            ResultConfig.SwitchBackDelaySeconds = switchBackDelay;
            ResultConfig.ShowPendingSwitchStatus = ShowPendingSwitchStatusCheckBox.IsChecked == true;
            ResultConfig.SyncBehavior = syncBehavior;
            ResultConfig.PriorityMode = priorityMode;
            ResultConfig.EnablePowerAwareness = EnablePowerAwarenessCheckBox.IsChecked == true;
            ResultConfig.BatteryDefaultMode = BatteryDefaultModeComboBox.SelectedItem is TargetMode batteryMode
                ? batteryMode
                : TargetMode.Silent;
            ResultConfig.PreventTurboOnBattery = PreventTurboOnBatteryCheckBox.IsChecked == true;
            ResultConfig.ShowActiveMatch = ShowActiveMatchCheckBox.IsChecked == true;
            ResultConfig.ShowFailureNotifications = ShowFailureNotificationsCheckBox.IsChecked == true;

            DialogResult = true;
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}
