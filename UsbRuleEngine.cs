using System;
using System.Collections.Generic;
using System.Linq;

namespace UsbDeepCleanTool.WinForms
{
    internal enum UsbTargetFilter
    {
        All,
        Adb,
        Fastboot,
        Camera,
        Microphone
    }

    internal sealed class UsbRuleEngine
    {
        private static readonly string[] AndroidVidList =
        {
            "18d1", "04e8", "2717", "22d9", "2a70", "0bb4", "12d1", "17ef", "2eef", "05c6"
        };

        public void Apply(UsbDeviceInfo device)
        {
            var corpus = device.SearchCorpus;
            var reasons = new List<string>();

            device.IsMassStorage =
                StartsWithIgnoreCase(device.InstanceId, "USBSTOR\\") ||
                ContainsAny(corpus, "usbstor", "mass storage", "class_08", "disk&ven_") ||
                StringEquals(device.ClassName, "DiskDrive");

            device.IsHubOrController =
                ContainsAny(corpus,
                    "root hub",
                    "generic usb hub",
                    "generic superspeed usb hub",
                    "host controller",
                    "usb xhci compliant host controller") ||
                ServiceEquals(device, "usbhub", "usbhub3", "usbxhci", "ucx01000");

            device.IsCompositeParent =
                ContainsAny(corpus, "usb composite device") ||
                ServiceEquals(device, "usbccgp");

            if (ContainsAny(corpus, "fastboot", "bootloader interface", "android bootloader"))
            {
                device.IsFastboot = true;
                reasons.Add("keyword:fastboot");
            }

            if (ContainsAny(corpus, "adb", "android composite adb interface", "interface_adb", "android adb"))
            {
                device.IsAdb = true;
                reasons.Add("keyword:adb");
            }

            foreach (var vid in AndroidVidList)
            {
                if (ContainsVid(device, vid) && ContainsAny(corpus, "adb", "android", "winusb", "composite", "google", "samsung", "xiaomi", "oneplus", "qualcomm"))
                {
                    device.IsAdb = true;
                    reasons.Add("vid:" + vid);
                    break;
                }
            }

            device.IsCamera =
                StringEquals(device.ClassName, "Image") ||
                StringEquals(device.ClassName, "Camera") ||
                ContainsAny(corpus, "camera", "uvc", "usb video", "usbvideo", "webcam");

            if (device.IsCamera)
            {
                reasons.Add("camera");
            }

            device.IsMicrophone =
                ContainsAny(corpus, "microphone", "uac", "usb audio", "audio input", "capture device") ||
                (StringEquals(device.ClassName, "Media") && ContainsAny(corpus, "audio", "mic"));

            if (device.IsMicrophone)
            {
                reasons.Add("mic");
            }

            device.MatchReason = string.Join(" | ", reasons.Distinct(StringComparer.OrdinalIgnoreCase));
        }

        public bool MatchesTarget(UsbDeviceInfo device, UsbTargetFilter filter)
        {
            switch (filter)
            {
                case UsbTargetFilter.Adb:
                    return device.IsAdb;
                case UsbTargetFilter.Fastboot:
                    return device.IsFastboot;
                case UsbTargetFilter.Camera:
                    return device.IsCamera;
                case UsbTargetFilter.Microphone:
                    return device.IsMicrophone;
                default:
                    return true;
            }
        }

        public bool IsProtected(UsbDeviceInfo device, bool includeHid, bool aggressiveOfflineCleanup, out string reason)
        {
            var corpus = device.SearchCorpus;
            var className = (device.ClassName ?? string.Empty).ToLowerInvariant();
            var relaxOfflineProtection = aggressiveOfflineCleanup && !device.Present;

            if (device.IsHubOrController)
            {
                reason = "保护 Hub/Controller";
                return true;
            }

            if (device.IsCompositeParent && !relaxOfflineProtection)
            {
                reason = "保护 Composite 父设备";
                return true;
            }

            if (!includeHid)
            {
                if ((className == "hidclass" || className == "keyboard" || className == "mouse") && !relaxOfflineProtection)
                {
                    reason = "默认保护 HID/键鼠";
                    return true;
                }

                if (ContainsAny(corpus, "keyboard", "mouse", "touchpad") && !relaxOfflineProtection)
                {
                    reason = "默认保护人工输入设备";
                    return true;
                }
            }

            reason = null;
            return false;
        }

        public static UsbTargetFilter Parse(string value)
        {
            switch ((value ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "adb":
                    return UsbTargetFilter.Adb;
                case "fastboot":
                    return UsbTargetFilter.Fastboot;
                case "camera":
                    return UsbTargetFilter.Camera;
                case "mic":
                case "microphone":
                    return UsbTargetFilter.Microphone;
                default:
                    return UsbTargetFilter.All;
            }
        }

        public static string ToDisplayText(UsbTargetFilter filter)
        {
            switch (filter)
            {
                case UsbTargetFilter.Adb:
                    return "ADB";
                case UsbTargetFilter.Fastboot:
                    return "Fastboot";
                case UsbTargetFilter.Camera:
                    return "Camera";
                case UsbTargetFilter.Microphone:
                    return "Microphone";
                default:
                    return "All";
            }
        }

        private static bool ContainsVid(UsbDeviceInfo device, string vid)
        {
            var corpus = device.SearchCorpus;
            return corpus.IndexOf("vid_" + vid, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool ContainsAny(string text, params string[] values)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            return values.Any(v => text.IndexOf(v, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static bool StartsWithIgnoreCase(string text, string prefix)
        {
            return !string.IsNullOrWhiteSpace(text) && text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        private static bool ServiceEquals(UsbDeviceInfo device, params string[] values)
        {
            var s = device.ServiceName ?? string.Empty;
            return values.Any(v => s.Equals(v, StringComparison.OrdinalIgnoreCase));
        }

        private static bool StringEquals(string a, string b)
        {
            return string.Equals(a ?? string.Empty, b ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        }
    }
}