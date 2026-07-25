using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace UsbDeepCleanTool.WinForms
{
    internal sealed class CleanupOptions
    {
        public bool Apply { get; set; }
        public bool IncludePresent { get; set; }
        public bool IncludeHid { get; set; }
        public bool RegistryScrub { get; set; }
        public bool DeepRegistryScrub { get; set; }
        public bool AggressiveOfflineCleanup { get; set; }
        public bool IncludeDerivedSoftwareDevices { get; set; }
        public bool IncludeOfflineStorageDevices { get; set; }
        public bool IncludeOfflineAudioMediaDevices { get; set; }
        public bool IncludeOfflineHidDevices { get; set; }
        public UsbTargetFilter TargetFilter { get; set; } = UsbTargetFilter.All;
    }

    internal sealed class CleanupPlanItem
    {
        public UsbDeviceInfo Device { get; set; }
        public string Reason { get; set; }
    }

    internal sealed class CleanupPlan
    {
        public List<CleanupPlanItem> Candidates { get; } = new List<CleanupPlanItem>();
        public List<string> ProtectedSkips { get; } = new List<string>();
    }

    internal sealed class CleanupResult
    {
        public int RemovedCount { get; set; }
        public int RemoveFailedCount { get; set; }
        public int RegistryKeyDeletedCount { get; set; }
        public int RegistryValueDeletedCount { get; set; }
        public List<string> Messages { get; } = new List<string>();
    }

    internal sealed class UsbCleanupService
    {
        private readonly UsbRuleEngine _rules = new UsbRuleEngine();
        private readonly UsbRegistryDeepCleaner _registryCleaner = new UsbRegistryDeepCleaner();

        public List<UsbDeviceInfo> ScanAllDevices()
        {
            var results = new List<UsbDeviceInfo>();
            var infoSet = NativeMethods.SetupDiGetClassDevs(IntPtr.Zero, null, IntPtr.Zero, NativeMethods.DIGCF_ALLCLASSES);

            if (infoSet == NativeMethods.InvalidHandleValue)
            {
                throw new InvalidOperationException("SetupDiGetClassDevs 失败。");
            }

            try
            {
                uint index = 0;

                while (true)
                {
                    var infoData = new NativeMethods.SP_DEVINFO_DATA
                    {
                        cbSize = (uint)Marshal.SizeOf(typeof(NativeMethods.SP_DEVINFO_DATA))
                    };

                    if (!NativeMethods.SetupDiEnumDeviceInfo(infoSet, index, ref infoData))
                    {
                        var error = Marshal.GetLastWin32Error();
                        if (error == NativeMethods.ERROR_NO_MORE_ITEMS)
                        {
                            break;
                        }

                        throw new InvalidOperationException("SetupDiEnumDeviceInfo 失败: " + NativeMethods.DescribeWin32Error(error));
                    }

                    var device = BuildDevice(infoSet, infoData);
                    if (device != null)
                    {
                        results.Add(device);
                    }

                    index++;
                }
            }
            finally
            {
                NativeMethods.SetupDiDestroyDeviceInfoList(infoSet);
            }

            return results;
        }

        public CleanupPlan BuildPlan(IReadOnlyCollection<UsbDeviceInfo> devices, CleanupOptions options)
        {
            options = options ?? new CleanupOptions();
            var plan = new CleanupPlan();

            foreach (var d in (devices ?? new List<UsbDeviceInfo>()).Where(x => x != null).OrderBy(x => x.Present).ThenBy(x => x.DisplayName))
            {
                var isDerivedOfflineSoftware = IsDerivedOfflineSoftwareDevice(d);
                var isOfflineStorageGhost = IsOfflineStorageGhost(d);
                var isOfflineAudioGhost = IsOfflineAudioMediaGhost(d);
                var isOfflineHidGhost = IsOfflineHidGhost(d);

                if (!d.IsUsbRelated && !isDerivedOfflineSoftware && !isOfflineStorageGhost && !isOfflineAudioGhost && !isOfflineHidGhost) continue;
                if (isDerivedOfflineSoftware && !options.IncludeDerivedSoftwareDevices)
                {
                    plan.ProtectedSkips.Add(d.DisplayName + " | " + d.InstanceId + " | 默认保护离线派生软件设备");
                    continue;
                }
                if (isOfflineStorageGhost && !options.IncludeOfflineStorageDevices)
                {
                    plan.ProtectedSkips.Add(d.DisplayName + " | " + d.InstanceId + " | 默认保护离线存储残留");
                    continue;
                }
                if (isOfflineAudioGhost && !options.IncludeOfflineAudioMediaDevices)
                {
                    plan.ProtectedSkips.Add(d.DisplayName + " | " + d.InstanceId + " | 默认保护离线音频/媒体残留");
                    continue;
                }
                if (isOfflineHidGhost && !options.IncludeOfflineHidDevices)
                {
                    plan.ProtectedSkips.Add(d.DisplayName + " | " + d.InstanceId + " | 默认保护离线 HID/键鼠残留");
                    continue;
                }
                if (d.Present && !options.IncludePresent) continue;
                if (!_rules.MatchesTarget(d, options.TargetFilter)) continue;

                var includeHidForThisDevice = options.IncludeHid || (options.IncludeOfflineHidDevices && isOfflineHidGhost);
                string protectReason;
                if (_rules.IsProtected(d, includeHidForThisDevice, options.AggressiveOfflineCleanup, out protectReason))
                {
                    plan.ProtectedSkips.Add(d.DisplayName + " | " + d.InstanceId + " | " + protectReason);
                    continue;
                }

                plan.Candidates.Add(new CleanupPlanItem
                {
                    Device = d,
                    Reason = BuildReason(d, options)
                });
            }

            return plan;
        }

        public CleanupResult Execute(CleanupPlan plan, CleanupOptions options, Action<string> progress = null)
        {
            options = options ?? new CleanupOptions();
            var result = new CleanupResult();
            var total = plan?.Candidates?.Count ?? 0;
            var index = 0;

            foreach (var item in plan.Candidates)
            {
                index++;
                progress?.Invoke("[PROGRESS] " + index + "/" + total + " 处理 " + item.Device.DisplayName + " | " + item.Device.InstanceId);

                string removeMessage;
                if (TryRemoveDeviceNode(item.Device.InstanceId, out removeMessage))
                {
                    result.RemovedCount++;
                    var line = "[REMOVE OK] " + item.Device.InstanceId + " | " + removeMessage;
                    result.Messages.Add(line);
                    progress?.Invoke(line);
                }
                else
                {
                    result.RemoveFailedCount++;
                    var line = "[REMOVE NG] " + item.Device.InstanceId + " | " + removeMessage;
                    result.Messages.Add(line);
                    progress?.Invoke(line);
                }

                if (options.RegistryScrub)
                {
                    progress?.Invoke("[REG START] " + item.Device.InstanceId);
                    var reg = _registryCleaner.Clean(item.Device, options.DeepRegistryScrub);
                    result.RegistryKeyDeletedCount += reg.DeletedKeyCount;
                    result.RegistryValueDeletedCount += reg.DeletedValueCount;

                    foreach (var m in reg.Messages)
                    {
                        var line = "[REG] " + item.Device.InstanceId + " | " + m;
                        result.Messages.Add(line);
                        progress?.Invoke(line);
                    }
                }
            }

            return result;
        }

        public bool Rescan(out string message)
        {
            uint root;
            var cr = NativeMethods.CM_Locate_DevNode(out root, null, 0);
            if (cr != NativeMethods.CR_SUCCESS)
            {
                message = "CM_Locate_DevNode 失败。";
                return false;
            }

            cr = NativeMethods.CM_Reenumerate_DevNode(root, 0);
            if (cr != NativeMethods.CR_SUCCESS)
            {
                message = "CM_Reenumerate_DevNode 失败。";
                return false;
            }

            message = "PnP 重扫完成。";
            return true;
        }

        private UsbDeviceInfo BuildDevice(IntPtr infoSet, NativeMethods.SP_DEVINFO_DATA infoData)
        {
            var device = new UsbDeviceInfo
            {
                InstanceId = NativeMethods.GetDeviceInstanceIdString(infoSet, ref infoData),
                FriendlyName = NativeMethods.GetDeviceRegistryString(infoSet, ref infoData, NativeMethods.SPDRP_FRIENDLYNAME),
                Description = NativeMethods.GetDeviceRegistryString(infoSet, ref infoData, NativeMethods.SPDRP_DEVICEDESC),
                ClassName = NativeMethods.GetDeviceRegistryString(infoSet, ref infoData, NativeMethods.SPDRP_CLASS),
                EnumeratorName = NativeMethods.GetDeviceRegistryString(infoSet, ref infoData, NativeMethods.SPDRP_ENUMERATOR_NAME),
                ServiceName = NativeMethods.GetDeviceRegistryString(infoSet, ref infoData, NativeMethods.SPDRP_SERVICE),
                HardwareIds = NativeMethods.GetDeviceRegistryMultiString(infoSet, ref infoData, NativeMethods.SPDRP_HARDWAREID),
                DevInst = infoData.DevInst,
                Present = IsPresent(infoData.DevInst)
            };

            if (string.IsNullOrWhiteSpace(device.InstanceId))
            {
                device.InstanceId = NativeMethods.GetDeviceIdFromDevInst(infoData.DevInst);
            }

            device.IsUsbRelated = IsUsbRelated(device);
            _rules.Apply(device);
            return device;
        }

        private static bool IsPresent(uint devInst)
        {
            uint status;
            uint problem;
            var cr = NativeMethods.CM_Get_DevNode_Status(out status, out problem, devInst, 0);
            return cr == NativeMethods.CR_SUCCESS && (status & NativeMethods.DN_PRESENT) != 0;
        }

        private static bool IsUsbRelated(UsbDeviceInfo device)
        {
            if (LooksLikeUsb(device.InstanceId)) return true;
            if (string.Equals(device.EnumeratorName, "USB", StringComparison.OrdinalIgnoreCase)) return true;
            if ((device.HardwareIds ?? new string[0]).Any(LooksLikeUsb)) return true;
            if (HasUsbTextMarkers(device)) return true;
            if (IsDerivedOfflineSoftwareDevice(device)) return true;
            if (IsOfflineStorageGhost(device)) return true;
            if (IsOfflineAudioMediaGhost(device)) return true;
            if (IsOfflineHidGhost(device)) return true;
            return HasUsbAncestor(device.DevInst);
        }

        private static bool HasUsbAncestor(uint devInst)
        {
            var current = devInst;

            for (int depth = 0; depth < 12; depth++)
            {
                var id = NativeMethods.GetDeviceIdFromDevInst(current);
                if (LooksLikeUsb(id)) return true;

                uint parent;
                var cr = NativeMethods.CM_Get_Parent(out parent, current, 0);
                if (cr != NativeMethods.CR_SUCCESS)
                {
                    return false;
                }

                current = parent;
            }

            return false;
        }

        private static bool LooksLikeUsb(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return false;

            return id.StartsWith("USB\\", StringComparison.OrdinalIgnoreCase)
                || id.StartsWith("USBSTOR\\", StringComparison.OrdinalIgnoreCase)
                || id.StartsWith("SWD\\WPDBUSENUM\\", StringComparison.OrdinalIgnoreCase);
        }

        private static bool HasUsbTextMarkers(UsbDeviceInfo device)
        {
            var corpus = string.Join(" ", new[]
            {
                device.InstanceId,
                device.FriendlyName,
                device.Description,
                device.ClassName,
                device.EnumeratorName,
                device.ServiceName,
                device.HardwareIdSummary
            }.Where(v => !string.IsNullOrWhiteSpace(v))).ToLowerInvariant();

            return corpus.Contains("usb")
                || corpus.Contains("usbstor")
                || corpus.Contains("winusb")
                || corpus.Contains("adb")
                || corpus.Contains("fastboot")
                || corpus.Contains("mtp")
                || corpus.Contains("uvc")
                || corpus.Contains("uac");
        }

        private static bool IsDerivedOfflineSoftwareDevice(UsbDeviceInfo device)
        {
            if (device == null || device.Present) return false;
            var corpus = device.SearchCorpus;
            return (device.InstanceId ?? string.Empty).StartsWith("SWD\\", StringComparison.OrdinalIgnoreCase)
                && (corpus.Contains("media foundation sensor group") || corpus.Contains("sensor group") || corpus.Contains("softwaredevice"));
        }

        private static bool IsOfflineStorageGhost(UsbDeviceInfo device)
        {
            if (device == null || device.Present) return false;
            var corpus = device.SearchCorpus;
            return corpus.Contains("usbstor") || corpus.Contains("diskdrive") || corpus.Contains("disk drive") || corpus.Contains("volume") || corpus.Contains("portable device") || corpus.Contains("wpdbusenum") || corpus.Contains("storage");
        }

        private static bool IsOfflineAudioMediaGhost(UsbDeviceInfo device)
        {
            if (device == null || device.Present) return false;
            var corpus = device.SearchCorpus;
            return corpus.Contains("mmdevapi") || corpus.Contains("audioendpoint") || corpus.Contains("audio endpoint") || corpus.Contains("speakerphone") || corpus.Contains("echo cancelling") || corpus.Contains("microphone") || corpus.Contains("owl bar") || corpus.Contains("rally bar") || corpus.Contains("media foundation sensor group");
        }

        private static bool IsOfflineHidGhost(UsbDeviceInfo device)
        {
            if (device == null || device.Present) return false;
            var className = (device.ClassName ?? string.Empty).ToLowerInvariant();
            var corpus = device.SearchCorpus;
            return className == "hidclass" || className == "keyboard" || className == "mouse" || corpus.Contains("hid-compliant") || corpus.Contains("keyboard") || corpus.Contains("mouse") || corpus.Contains("touchpad");
        }

        private string BuildReason(UsbDeviceInfo device, CleanupOptions options)
        {
            var list = new List<string>();
            list.Add(device.Present ? "显式允许处理在线设备" : "Ghost 设备");
            if (device.IsAdb) list.Add("ADB");
            if (device.IsFastboot) list.Add("Fastboot");
            if (device.IsCamera) list.Add("Camera");
            if (device.IsMicrophone) list.Add("Mic");
            if (device.IsMassStorage) list.Add("MassStorage");
            if (IsDerivedOfflineSoftwareDevice(device)) list.Add("DerivedSoftware");
            if (IsOfflineStorageGhost(device)) list.Add("StorageGhost");
            if (IsOfflineAudioMediaGhost(device)) list.Add("AudioMediaGhost");
            if (IsOfflineHidGhost(device)) list.Add("HidGhost");
            if (!string.IsNullOrWhiteSpace(device.MatchReason)) list.Add(device.MatchReason);
            if (options.DeepRegistryScrub) list.Add("DeepReg");
            return string.Join(" | ", list.Distinct(StringComparer.OrdinalIgnoreCase));
        }

        private static bool TryRemoveDeviceNode(string instanceId, out string message)
        {
            var infoSet = NativeMethods.SetupDiGetClassDevs(IntPtr.Zero, null, IntPtr.Zero, NativeMethods.DIGCF_ALLCLASSES);
            if (infoSet == NativeMethods.InvalidHandleValue)
            {
                message = "SetupDiGetClassDevs 失败。";
                return false;
            }

            try
            {
                var infoData = new NativeMethods.SP_DEVINFO_DATA
                {
                    cbSize = (uint)Marshal.SizeOf(typeof(NativeMethods.SP_DEVINFO_DATA))
                };

                if (!NativeMethods.SetupDiOpenDeviceInfo(infoSet, instanceId, IntPtr.Zero, 0, ref infoData))
                {
                    var error = Marshal.GetLastWin32Error();
                    message = "SetupDiOpenDeviceInfo 失败: " + NativeMethods.DescribeWin32Error(error);
                    return false;
                }

                if (!NativeMethods.SetupDiRemoveDevice(infoSet, ref infoData))
                {
                    var error = Marshal.GetLastWin32Error();
                    message = "SetupDiRemoveDevice 失败: " + NativeMethods.DescribeWin32Error(error);
                    return false;
                }

                message = "设备节点删除成功。";
                return true;
            }
            finally
            {
                NativeMethods.SetupDiDestroyDeviceInfoList(infoSet);
            }
        }
    }
}