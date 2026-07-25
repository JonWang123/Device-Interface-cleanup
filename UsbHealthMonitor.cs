using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace UsbDeepCleanTool.WinForms
{
    internal sealed class UsbHealthMonitorOptions
    {
        public int PollIntervalMs { get; set; } = 3000;
        public int SlowScanWarningMs { get; set; } = 1500;
        public int MissingThreshold { get; set; } = 3;
        public bool AutoRecover { get; set; } = true;
        public UsbTargetFilter TargetFilter { get; set; } = UsbTargetFilter.All;
    }

    internal sealed class UsbHealthMonitor : IDisposable
    {
        private readonly UsbCleanupService _service;
        private readonly UsbRecoveryWorkflow _recovery;
        private readonly UsbHealthMonitorOptions _options;

        private Timer _timer;
        private int _tickFlag;
        private int _missingCycles;
        private bool _disposed;
        private Dictionary<string, UsbDeviceInfo> _lastMap = new Dictionary<string, UsbDeviceInfo>(StringComparer.OrdinalIgnoreCase);

        public UsbHealthMonitor(UsbCleanupService service, UsbHealthMonitorOptions options)
        {
            _service = service;
            _options = options ?? new UsbHealthMonitorOptions();
            _recovery = new UsbRecoveryWorkflow(_service);
        }

        public event EventHandler<string> LogReceived;

        public bool IsRunning => _timer != null;

        public void Start()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(UsbHealthMonitor));
            if (_timer != null) return;

            _timer = new Timer(OnTick, null, 0, _options.PollIntervalMs);
            Publish("监控已启动，轮询周期 " + _options.PollIntervalMs + " ms。");
        }

        public void Stop()
        {
            _timer?.Dispose();
            _timer = null;
            Publish("监控已停止。");
        }

        public void Dispose()
        {
            if (_disposed) return;
            Stop();
            _disposed = true;
        }

        private void OnTick(object state)
        {
            if (Interlocked.Exchange(ref _tickFlag, 1) == 1)
            {
                return;
            }

            try
            {
                var sw = Stopwatch.StartNew();
                var devices = _service.ScanAllDevices().Where(d => d.IsUsbRelated).ToList();
                sw.Stop();

                if (sw.ElapsedMilliseconds >= _options.SlowScanWarningMs)
                {
                    Publish("[慢扫描告警] 本次扫描耗时 " + sw.ElapsedMilliseconds + " ms。");
                }

                EmitTopologyChanges(devices);
                EvaluateTargetHealth(devices);
            }
            catch (Exception ex)
            {
                Publish("[监控异常] " + ex.Message);
            }
            finally
            {
                Interlocked.Exchange(ref _tickFlag, 0);
            }
        }

        private void EmitTopologyChanges(IReadOnlyCollection<UsbDeviceInfo> devices)
        {
            var current = devices.ToDictionary(
                d => d.InstanceId ?? Guid.NewGuid().ToString("N"),
                d => d,
                StringComparer.OrdinalIgnoreCase);

            foreach (var added in current.Keys.Except(_lastMap.Keys, StringComparer.OrdinalIgnoreCase).Take(20))
            {
                var d = current[added];
                Publish("[新增] " + d.DisplayName + " | " + d.Tags);
            }

            foreach (var removed in _lastMap.Keys.Except(current.Keys, StringComparer.OrdinalIgnoreCase).Take(20))
            {
                var d = _lastMap[removed];
                Publish("[移除] " + d.DisplayName + " | " + d.Tags);
            }

            _lastMap = current;
        }

        private void EvaluateTargetHealth(IReadOnlyCollection<UsbDeviceInfo> devices)
        {
            var present = CountPresentTargets(devices, _options.TargetFilter);
            if (present > 0)
            {
                if (_missingCycles > 0)
                {
                    Publish("[恢复] 目标设备重新在线。");
                }

                _missingCycles = 0;
                return;
            }

            _missingCycles++;
            Publish("[目标缺失] 连续缺失 " + _missingCycles + " 轮。");

            if (!_options.AutoRecover || _missingCycles < _options.MissingThreshold)
            {
                return;
            }

            var recovery = _recovery.Execute(new RecoveryOptions
            {
                TargetFilter = _options.TargetFilter,
                RegistryScrub = true,
                DeepRegistryScrub = true
            });

            foreach (var line in recovery.Messages)
            {
                Publish("[RECOVER] " + line);
            }

            _missingCycles = 0;
        }

        private static int CountPresentTargets(IReadOnlyCollection<UsbDeviceInfo> devices, UsbTargetFilter filter)
        {
            switch (filter)
            {
                case UsbTargetFilter.Adb:
                    return devices.Count(d => d.Present && d.IsAdb);
                case UsbTargetFilter.Fastboot:
                    return devices.Count(d => d.Present && d.IsFastboot);
                case UsbTargetFilter.Camera:
                    return devices.Count(d => d.Present && d.IsCamera);
                case UsbTargetFilter.Microphone:
                    return devices.Count(d => d.Present && d.IsMicrophone);
                default:
                    return devices.Count(d => d.Present && (d.IsAdb || d.IsFastboot || d.IsCamera || d.IsMicrophone));
            }
        }

        private void Publish(string text)
        {
            LogReceived?.Invoke(this, "[" + DateTime.Now.ToString("HH:mm:ss.fff") + "] " + text);
        }
    }
}