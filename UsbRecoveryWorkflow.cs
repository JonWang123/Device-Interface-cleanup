using System.Collections.Generic;
using System.Linq;

namespace UsbDeepCleanTool.WinForms
{
    internal sealed class RecoveryOptions
    {
        public UsbTargetFilter TargetFilter { get; set; } = UsbTargetFilter.All;
        public bool IncludeHid { get; set; }
        public bool RegistryScrub { get; set; } = true;
        public bool DeepRegistryScrub { get; set; } = true;
        public int MaxCleanupCandidates { get; set; } = 30;
    }

    internal sealed class RecoveryResult
    {
        public bool Success { get; set; }
        public int InitialPresentTargetCount { get; set; }
        public int FinalPresentTargetCount { get; set; }
        public List<string> Messages { get; } = new List<string>();
    }

    internal sealed class UsbRecoveryWorkflow
    {
        private readonly UsbCleanupService _service;

        public UsbRecoveryWorkflow(UsbCleanupService service)
        {
            _service = service;
        }

        public RecoveryResult Execute(RecoveryOptions options)
        {
            options = options ?? new RecoveryOptions();
            var result = new RecoveryResult();

            var before = _service.ScanAllDevices().Where(d => d.IsUsbRelated).ToList();
            result.InitialPresentTargetCount = CountPresentTargets(before, options.TargetFilter);
            result.Messages.Add("初始目标在线数: " + result.InitialPresentTargetCount);

            if (result.InitialPresentTargetCount > 0)
            {
                result.Success = true;
                result.FinalPresentTargetCount = result.InitialPresentTargetCount;
                result.Messages.Add("目标设备已在线，无需恢复。");
                return result;
            }

            string message;
            result.Messages.Add(_service.Rescan(out message) ? "[RESCAN] " + message : "[RESCAN NG] " + message);

            var afterRescan = _service.ScanAllDevices().Where(d => d.IsUsbRelated).ToList();
            var countAfterRescan = CountPresentTargets(afterRescan, options.TargetFilter);
            result.Messages.Add("重扫后目标在线数: " + countAfterRescan);

            if (countAfterRescan > 0)
            {
                result.Success = true;
                result.FinalPresentTargetCount = countAfterRescan;
                result.Messages.Add("重扫已恢复目标设备。");
                return result;
            }

            var plan = _service.BuildPlan(afterRescan, new CleanupOptions
            {
                Apply = true,
                IncludePresent = false,
                IncludeHid = options.IncludeHid,
                RegistryScrub = options.RegistryScrub,
                DeepRegistryScrub = options.DeepRegistryScrub,
                TargetFilter = options.TargetFilter
            });

            if (plan.Candidates.Count > options.MaxCleanupCandidates)
            {
                plan.Candidates.RemoveRange(
                    options.MaxCleanupCandidates,
                    plan.Candidates.Count - options.MaxCleanupCandidates);
                result.Messages.Add("候选过多，已裁剪为前 " + options.MaxCleanupCandidates + " 项。");
            }

            result.Messages.Add("Ghost 清理候选数: " + plan.Candidates.Count);

            var cleanupResult = _service.Execute(plan, new CleanupOptions
            {
                Apply = true,
                IncludePresent = false,
                IncludeHid = options.IncludeHid,
                RegistryScrub = options.RegistryScrub,
                DeepRegistryScrub = options.DeepRegistryScrub,
                TargetFilter = options.TargetFilter
            });

            foreach (var line in cleanupResult.Messages)
            {
                result.Messages.Add(line);
            }

            result.Messages.Add(_service.Rescan(out message) ? "[FINAL RESCAN] " + message : "[FINAL RESCAN NG] " + message);

            var finalDevices = _service.ScanAllDevices().Where(d => d.IsUsbRelated).ToList();
            result.FinalPresentTargetCount = CountPresentTargets(finalDevices, options.TargetFilter);
            result.Success = result.FinalPresentTargetCount > 0;
            result.Messages.Add("最终目标在线数: " + result.FinalPresentTargetCount);

            return result;
        }

        private static int CountPresentTargets(IReadOnlyCollection<UsbDeviceInfo> devices, UsbTargetFilter targetFilter)
        {
            switch (targetFilter)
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
    }
}