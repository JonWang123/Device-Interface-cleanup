using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Security.Principal;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace UsbDeepCleanTool.WinForms
{
    internal sealed class MainForm : Form
    {
        private readonly UsbCleanupService _service = new UsbCleanupService();
        private readonly UsbRecoveryWorkflow _recoveryWorkflow;
        private UsbHealthMonitor _monitor;

        private readonly DataGridView _grid = new DataGridView();
        private readonly RichTextBox _logBox = new RichTextBox();
        private readonly ComboBox _cmbTarget = new ComboBox();
        private readonly CheckBox _chkIncludePresent = new CheckBox();
        private readonly CheckBox _chkIncludeHid = new CheckBox();
        private readonly CheckBox _chkRegistryScrub = new CheckBox();
        private readonly CheckBox _chkDeepRegistryScrub = new CheckBox();
        private readonly CheckBox _chkUseSystemForRegClean = new CheckBox();
        private readonly CheckBox _chkAggressiveOfflineCleanup = new CheckBox();
        private readonly CheckBox _chkIncludeDerivedSoftwareDevices = new CheckBox();
        private readonly CheckBox _chkIncludeOfflineStorageDevices = new CheckBox();
        private readonly CheckBox _chkIncludeOfflineAudioMediaDevices = new CheckBox();
        private readonly CheckBox _chkIncludeOfflineHidDevices = new CheckBox();
        private readonly CheckBox _chkConfirmApply = new CheckBox();
        private readonly NumericUpDown _numInterval = new NumericUpDown();
        private readonly NumericUpDown _numMissingThreshold = new NumericUpDown();

        private readonly Button _btnScan = new Button();
        private readonly Button _btnPlan = new Button();
        private readonly Button _btnClean = new Button();
        private readonly Button _btnRescan = new Button();
        private readonly Button _btnRecover = new Button();
        private readonly Button _btnStartMonitor = new Button();
        private readonly Button _btnStopMonitor = new Button();

        private readonly ToolStripStatusLabel _statusMain = new ToolStripStatusLabel();
        private readonly ToolStripStatusLabel _statusDetail = new ToolStripStatusLabel();

        private List<UsbDeviceInfo> _lastDevices = new List<UsbDeviceInfo>();
        private CleanupPlan _lastPlan;

        public MainForm()
        {
            _recoveryWorkflow = new UsbRecoveryWorkflow(_service);

            Text = "USB Deep Clean Tool - WinForms";
            Width = 1600;
            Height = 920;
            StartPosition = FormStartPosition.CenterScreen;

            BuildUi();

            Shown += async (s, e) => await RefreshGridAsync(false);
            FormClosing += OnFormClosing;
        }

        private void BuildUi()
        {
            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3
            };
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(root);

            var top = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                Padding = new Padding(8),
                WrapContents = true
            };

            _btnScan.Text = "扫描";
            _btnScan.Width = 90;
            _btnScan.Click += async (s, e) => await RefreshGridAsync(false);

            _btnPlan.Text = "生成计划";
            _btnPlan.Width = 90;
            _btnPlan.Click += async (s, e) => await RefreshGridAsync(true);

            _btnClean.Text = "执行清理";
            _btnClean.Width = 90;
            _btnClean.Click += async (s, e) => await ExecuteCleanupAsync();

            _btnRescan.Text = "PnP重扫";
            _btnRescan.Width = 90;
            _btnRescan.Click += async (s, e) => await ExecuteRescanAsync();

            _btnRecover.Text = "恢复流程";
            _btnRecover.Width = 90;
            _btnRecover.Click += async (s, e) => await ExecuteRecoveryAsync();

            _btnStartMonitor.Text = "开始监控";
            _btnStartMonitor.Width = 90;
            _btnStartMonitor.Click += (s, e) => StartMonitor();

            _btnStopMonitor.Text = "停止监控";
            _btnStopMonitor.Width = 90;
            _btnStopMonitor.Click += (s, e) => StopMonitor();

            _cmbTarget.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbTarget.Width = 120;
            _cmbTarget.Items.AddRange(new object[] { "All", "ADB", "Fastboot", "Camera", "Microphone" });
            _cmbTarget.SelectedIndex = 0;

            _chkIncludePresent.Text = "包含在线设备";
            _chkIncludeHid.Text = "包含 HID/键鼠";
            _chkRegistryScrub.Text = "注册表清理";
            _chkRegistryScrub.Checked = true;
            _chkDeepRegistryScrub.Text = "深度注册表清理";
            _chkDeepRegistryScrub.Checked = true;
            _chkUseSystemForRegClean.Text = "SYSTEM权限注册表清理";
            _chkUseSystemForRegClean.AutoSize = true;
            _chkAggressiveOfflineCleanup.Text = "激进离线清理";
            _chkAggressiveOfflineCleanup.AutoSize = true;
            _chkAggressiveOfflineCleanup.Checked = true;
            _chkIncludeDerivedSoftwareDevices.Text = "清理离线派生软件设备";
            _chkIncludeDerivedSoftwareDevices.AutoSize = true;
            _chkIncludeDerivedSoftwareDevices.Checked = true;
            _chkIncludeOfflineStorageDevices.Text = "清理离线存储残留";
            _chkIncludeOfflineStorageDevices.AutoSize = true;
            _chkIncludeOfflineStorageDevices.Checked = true;
            _chkIncludeOfflineAudioMediaDevices.Text = "清理离线音频/媒体残留";
            _chkIncludeOfflineAudioMediaDevices.AutoSize = true;
            _chkIncludeOfflineAudioMediaDevices.Checked = true;
            _chkIncludeOfflineHidDevices.Text = "清理离线 HID/键鼠残留";
            _chkIncludeOfflineHidDevices.AutoSize = true;
            _chkIncludeOfflineHidDevices.Checked = false;
            _chkConfirmApply.Text = "我确认允许真正执行删除";
            _chkConfirmApply.AutoSize = true;

            _numInterval.Minimum = 500;
            _numInterval.Maximum = 60000;
            _numInterval.Value = 3000;
            _numInterval.Width = 90;

            _numMissingThreshold.Minimum = 1;
            _numMissingThreshold.Maximum = 20;
            _numMissingThreshold.Value = 3;
            _numMissingThreshold.Width = 60;

            top.Controls.Add(_btnScan);
            top.Controls.Add(_btnPlan);
            top.Controls.Add(_btnClean);
            top.Controls.Add(_btnRescan);
            top.Controls.Add(_btnRecover);
            top.Controls.Add(_btnStartMonitor);
            top.Controls.Add(_btnStopMonitor);
            top.Controls.Add(new Label { Text = "目标", AutoSize = true, Padding = new Padding(8, 8, 0, 0) });
            top.Controls.Add(_cmbTarget);
            top.Controls.Add(_chkIncludePresent);
            top.Controls.Add(_chkIncludeHid);
            top.Controls.Add(_chkRegistryScrub);
            top.Controls.Add(_chkDeepRegistryScrub);
            top.Controls.Add(_chkUseSystemForRegClean);
            top.Controls.Add(_chkAggressiveOfflineCleanup);
            top.Controls.Add(_chkIncludeDerivedSoftwareDevices);
            top.Controls.Add(_chkIncludeOfflineStorageDevices);
            top.Controls.Add(_chkIncludeOfflineAudioMediaDevices);
            top.Controls.Add(_chkIncludeOfflineHidDevices);
            top.Controls.Add(_chkConfirmApply);
            top.Controls.Add(new Label { Text = "监控周期(ms)", AutoSize = true, Padding = new Padding(8, 8, 0, 0) });
            top.Controls.Add(_numInterval);
            top.Controls.Add(new Label { Text = "缺失阈值", AutoSize = true, Padding = new Padding(8, 8, 0, 0) });
            top.Controls.Add(_numMissingThreshold);

            root.Controls.Add(top, 0, 0);

            var split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                SplitterDistance = 560
            };

            BuildGrid();
            BuildLogBox();

            split.Panel1.Controls.Add(_grid);
            split.Panel2.Controls.Add(_logBox);

            root.Controls.Add(split, 0, 1);

            var status = new StatusStrip();
            _statusMain.Text = IsAdministrator() ? "管理员模式" : "非管理员模式";
            _statusDetail.Text = "就绪";
            status.Items.Add(_statusMain);
            status.Items.Add(new ToolStripStatusLabel { Spring = true });
            status.Items.Add(_statusDetail);

            root.Controls.Add(status, 0, 2);
        }

        private void BuildGrid()
        {
            _grid.Dock = DockStyle.Fill;
            _grid.ReadOnly = true;
            _grid.AllowUserToAddRows = false;
            _grid.AllowUserToDeleteRows = false;
            _grid.RowHeadersVisible = false;
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.AutoGenerateColumns = false;
            _grid.BackgroundColor = Color.White;
            _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells;

            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "计划", DataPropertyName = "PlanStatus" });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "状态", DataPropertyName = "PresentText" });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "名称", DataPropertyName = "DisplayName", Width = 220 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "类别", DataPropertyName = "ClassName" });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "服务", DataPropertyName = "ServiceName" });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "标签", DataPropertyName = "Tags", Width = 180 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "规则", DataPropertyName = "MatchReason", Width = 220 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "实例ID", DataPropertyName = "InstanceId", Width = 420 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "HWID", DataPropertyName = "HardwareIdSummary", Width = 520 });
        }

        private void BuildLogBox()
        {
            _logBox.Dock = DockStyle.Fill;
            _logBox.ReadOnly = true;
            _logBox.Font = new Font("Microsoft YaHei UI", 9f);
            _logBox.BackColor = Color.Black;
            _logBox.ForeColor = Color.LightGreen;
            _logBox.WordWrap = false;
        }

        private async Task RefreshGridAsync(bool buildPlan)
        {
            await RunBusyAsync(buildPlan ? "正在生成清理计划..." : "正在扫描 USB 设备...", async () =>
            {
                var devices = await Task.Run(() =>
                    _service.ScanAllDevices()
                        .Where(d => d.IsUsbRelated)
                        .OrderBy(d => d.Present ? 0 : 1)
                        .ThenBy(d => d.DisplayName)
                        .ToList());

                _lastDevices = devices;
                _lastPlan = buildPlan ? _service.BuildPlan(devices, GetCleanupOptions()) : null;

                BindGrid(_lastDevices, _lastPlan);

                if (buildPlan)
                {
                    AppendLog("生成计划完成: 候选=" + _lastPlan.Candidates.Count + ", 保护跳过=" + _lastPlan.ProtectedSkips.Count);
                }
                else
                {
                    AppendLog("扫描完成: USB 相关设备 " + _lastDevices.Count + " 项。");
                }

                UpdateStatus();
                await Task.CompletedTask;
            });
        }

        private async Task ExecuteCleanupAsync()
        {
            if (!_chkConfirmApply.Checked)
            {
                MessageBox.Show("请先勾选“我确认允许真正执行删除”。", "安全确认", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var confirm = MessageBox.Show(
                "将执行设备节点删除，并可能执行注册表清理。是否继续？",
                "确认执行清理",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);

            if (confirm != DialogResult.Yes)
            {
                return;
            }

            await RunBusyAsync("正在执行 USB 深度清理...", async () =>
            {
                var uiOptions = GetCleanupOptions();
                var executionOptions = BuildExecutionOptionsForCurrentRun();

                var devices = await Task.Run(() =>
                    _service.ScanAllDevices()
                        .Where(d => d.IsUsbRelated)
                        .OrderBy(d => d.Present ? 0 : 1)
                        .ThenBy(d => d.DisplayName)
                        .ToList());

                _lastDevices = devices;
                _lastPlan = _service.BuildPlan(devices, uiOptions);
                BindGrid(_lastDevices, _lastPlan);

                var offlineCount = _lastDevices.Count(d => !d.Present);
                AppendLog("开始清理: 离线设备=" + offlineCount
                    + ", 候选=" + _lastPlan.Candidates.Count
                    + ", 保护跳过=" + _lastPlan.ProtectedSkips.Count);

                if ((executionOptions.RegistryScrub || executionOptions.DeepRegistryScrub) && _lastPlan.Candidates.Count > 15)
                {
                    AppendLog("[提示] 当前候选较多，深度注册表清理可能持续较长时间，下面会实时输出进度日志。");
                }

                var result = await Task.Run(() => _service.Execute(_lastPlan, executionOptions, AppendLog));

                if (ShouldUseSystemRegistryCleanup(uiOptions))
                {
                    await ExecuteSystemRegistryCleanupAsync(_lastPlan, uiOptions);
                }

                AppendLog("清理完成: 删除成功=" + result.RemovedCount
                    + ", 删除失败=" + result.RemoveFailedCount
                    + ", RegKey=" + result.RegistryKeyDeletedCount
                    + ", RegValue=" + result.RegistryValueDeletedCount);

                string message;
                AppendLog(_service.Rescan(out message) ? "[RESCAN OK] " + message : "[RESCAN NG] " + message);

                await RefreshGridAsync(false);
            });
        }

        private async Task ExecuteRescanAsync()
        {
            await RunBusyAsync("正在执行 PnP 重扫...", async () =>
            {
                await Task.Run(() =>
                {
                    string message;
                    AppendLog(_service.Rescan(out message) ? "[手动重扫] " + message : "[手动重扫失败] " + message);
                });

                await RefreshGridAsync(false);
            });
        }

        private async Task ExecuteRecoveryAsync()
        {
            await RunBusyAsync("正在执行恢复流程...", async () =>
            {
                var result = await Task.Run(() => _recoveryWorkflow.Execute(new RecoveryOptions
                {
                    TargetFilter = GetSelectedTargetFilter(),
                    IncludeHid = _chkIncludeHid.Checked,
                    RegistryScrub = _chkRegistryScrub.Checked,
                    DeepRegistryScrub = _chkDeepRegistryScrub.Checked
                }));

                foreach (var line in result.Messages)
                {
                    AppendLog("[RECOVER] " + line);
                }

                AppendLog("恢复结果: " + (result.Success ? "成功" : "失败"));
                await RefreshGridAsync(false);
            });
        }

        private void StartMonitor()
        {
            if (_monitor != null && _monitor.IsRunning)
            {
                AppendLog("监控已在运行。");
                return;
            }

            StopMonitor();

            _monitor = new UsbHealthMonitor(_service, new UsbHealthMonitorOptions
            {
                PollIntervalMs = (int)_numInterval.Value,
                MissingThreshold = (int)_numMissingThreshold.Value,
                AutoRecover = true,
                TargetFilter = GetSelectedTargetFilter()
            });

            _monitor.LogReceived += OnMonitorLogReceived;
            _monitor.Start();
            AppendLog("监控启动: 周期=" + _numInterval.Value + "ms, 目标=" + _cmbTarget.Text);
            UpdateStatus();
        }

        private void StopMonitor()
        {
            if (_monitor == null)
            {
                return;
            }

            _monitor.LogReceived -= OnMonitorLogReceived;
            _monitor.Dispose();
            _monitor = null;
            AppendLog("监控停止。");
            UpdateStatus();
        }

        private void OnMonitorLogReceived(object sender, string e)
        {
            if (IsDisposed) return;

            if (InvokeRequired)
            {
                BeginInvoke(new Action(() => AppendLog(e)));
                return;
            }

            AppendLog(e);
        }

        private CleanupOptions GetCleanupOptions()
        {
            return new CleanupOptions
            {
                Apply = _chkConfirmApply.Checked,
                IncludePresent = _chkIncludePresent.Checked,
                IncludeHid = _chkIncludeHid.Checked,
                RegistryScrub = _chkRegistryScrub.Checked || _chkDeepRegistryScrub.Checked,
                DeepRegistryScrub = _chkDeepRegistryScrub.Checked,
                AggressiveOfflineCleanup = _chkAggressiveOfflineCleanup.Checked,
                IncludeDerivedSoftwareDevices = _chkIncludeDerivedSoftwareDevices.Checked,
                IncludeOfflineStorageDevices = _chkIncludeOfflineStorageDevices.Checked,
                IncludeOfflineAudioMediaDevices = _chkIncludeOfflineAudioMediaDevices.Checked,
                IncludeOfflineHidDevices = _chkIncludeOfflineHidDevices.Checked,
                TargetFilter = GetSelectedTargetFilter()
            };
        }

        private UsbTargetFilter GetSelectedTargetFilter()
        {
            switch ((_cmbTarget.SelectedItem ?? "All").ToString())
            {
                case "ADB":
                    return UsbTargetFilter.Adb;
                case "Fastboot":
                    return UsbTargetFilter.Fastboot;
                case "Camera":
                    return UsbTargetFilter.Camera;
                case "Microphone":
                    return UsbTargetFilter.Microphone;
                default:
                    return UsbTargetFilter.All;
            }
        }

        private bool ShouldUseSystemRegistryCleanup(CleanupOptions options)
        {
            return _chkUseSystemForRegClean.Checked && (options.RegistryScrub || options.DeepRegistryScrub);
        }

        private CleanupOptions BuildExecutionOptionsForCurrentRun()
        {
            var options = GetCleanupOptions();
            if (ShouldUseSystemRegistryCleanup(options))
            {
                options.RegistryScrub = false;
                options.DeepRegistryScrub = false;
            }
            return options;
        }

        private async Task ExecuteSystemRegistryCleanupAsync(CleanupPlan plan, CleanupOptions uiOptions)
        {
            if (plan == null || plan.Candidates.Count == 0)
            {
                return;
            }

            AppendLog("[SYSTEM] 开始执行 SYSTEM 权限注册表清理...");
            var response = await Task.Run(() => SelfSystemRegistryCleanupRunner.Run(plan.Candidates, uiOptions.DeepRegistryScrub));

            foreach (var line in response.Messages)
            {
                AppendLog("[SYSTEM] " + line);
            }

            AppendLog("[SYSTEM] 完成: Success=" + response.Success
                + ", RegKey=" + response.DeletedKeyCount
                + ", RegValue=" + response.DeletedValueCount
                + ", Error=" + response.ErrorCount);
        }

        private void BindGrid(IReadOnlyCollection<UsbDeviceInfo> devices, CleanupPlan plan)
        {
            var candidateMap = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var protectedMap = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (plan != null)
            {
                foreach (var item in plan.Candidates)
                {
                    if (item.Device != null && !string.IsNullOrWhiteSpace(item.Device.InstanceId))
                    {
                        candidateMap.Add(item.Device.InstanceId);
                    }
                }

                foreach (var line in plan.ProtectedSkips)
                {
                    var parts = line.Split(new[] { " | " }, StringSplitOptions.None);
                    if (parts.Length >= 2)
                    {
                        protectedMap.Add(parts[1]);
                    }
                }
            }

            var rows = devices.Select(d => new DeviceRow
            {
                PlanStatus = candidateMap.Contains(d.InstanceId) ? "候选" : protectedMap.Contains(d.InstanceId) ? "保护" : string.Empty,
                PresentText = d.Present ? "在线" : "离线",
                DisplayName = d.DisplayName,
                ClassName = d.ClassName,
                ServiceName = d.ServiceName,
                Tags = d.Tags,
                MatchReason = d.MatchReason,
                InstanceId = d.InstanceId,
                HardwareIdSummary = d.HardwareIdSummary
            }).ToList();

            _grid.DataSource = rows;

            foreach (DataGridViewRow row in _grid.Rows)
            {
                var data = row.DataBoundItem as DeviceRow;
                if (data == null) continue;

                if (data.PlanStatus == "候选")
                {
                    row.DefaultCellStyle.BackColor = Color.MistyRose;
                }
                else if (data.PlanStatus == "保护")
                {
                    row.DefaultCellStyle.BackColor = Color.Honeydew;
                }
                else if (data.PresentText == "离线")
                {
                    row.DefaultCellStyle.BackColor = Color.AliceBlue;
                }
            }
        }

        private async Task RunBusyAsync(string busyText, Func<Task> action)
        {
            SetBusy(true, busyText);

            try
            {
                await action();
            }
            catch (Exception ex)
            {
                var friendlyMessage = BuildFriendlyExceptionMessage(ex);
                AppendLog("[异常] " + friendlyMessage);
                MessageBox.Show(friendlyMessage, "执行失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false, "就绪");
            }
        }

        private void SetBusy(bool busy, string text)
        {
            _btnScan.Enabled = !busy;
            _btnPlan.Enabled = !busy;
            _btnClean.Enabled = !busy;
            _btnRescan.Enabled = !busy;
            _btnRecover.Enabled = !busy;
            _btnStartMonitor.Enabled = !busy;
            _btnStopMonitor.Enabled = !busy || (_monitor != null && _monitor.IsRunning);
            _statusDetail.Text = text;
        }

        private void UpdateStatus()
        {
            var monitorText = _monitor != null && _monitor.IsRunning ? "监控中" : "未监控";
            _statusDetail.Text = "设备数=" + _lastDevices.Count + ", 目标=" + _cmbTarget.Text + ", " + monitorText;
        }

        private void AppendLog(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            if (InvokeRequired)
            {
                BeginInvoke(new Action<string>(AppendLog), message);
                return;
            }

            if (_logBox.TextLength > 300000)
            {
                _logBox.Clear();
                _logBox.AppendText("[" + DateTime.Now.ToString("HH:mm:ss.fff") + "] 日志过长，已自动清空。" + Environment.NewLine);
            }

            _logBox.AppendText("[" + DateTime.Now.ToString("HH:mm:ss.fff") + "] " + message + Environment.NewLine);
            _logBox.SelectionStart = _logBox.TextLength;
            _logBox.ScrollToCaret();
        }

        private static string BuildFriendlyExceptionMessage(Exception ex)
        {
            if (ex is UnauthorizedAccessException || ex is System.Security.SecurityException)
            {
                return "权限不足，部分注册表键受系统保护，当前操作已被中止。请以管理员身份运行；若仍出现此提示，表示该键只能跳过，不能强制删除。";
            }

            var baseEx = ex.GetBaseException();
            return string.IsNullOrWhiteSpace(baseEx.Message)
                ? ex.GetType().Name
                : baseEx.Message;
        }

        private static bool IsAdministrator()
        {
            using (var identity = WindowsIdentity.GetCurrent())
            {
                var principal = new WindowsPrincipal(identity);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            StopMonitor();
        }

        private sealed class DeviceRow
        {
            public string PlanStatus { get; set; }
            public string PresentText { get; set; }
            public string DisplayName { get; set; }
            public string ClassName { get; set; }
            public string ServiceName { get; set; }
            public string Tags { get; set; }
            public string MatchReason { get; set; }
            public string InstanceId { get; set; }
            public string HardwareIdSummary { get; set; }
        }
    }
}