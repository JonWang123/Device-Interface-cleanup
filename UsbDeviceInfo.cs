using System;
using System.Collections.Generic;
using System.Linq;

namespace UsbDeepCleanTool.WinForms
{
    internal sealed class UsbDeviceInfo
    {
        public string InstanceId { get; set; }
        public string FriendlyName { get; set; }
        public string Description { get; set; }
        public string ClassName { get; set; }
        public string EnumeratorName { get; set; }
        public string ServiceName { get; set; }
        public IReadOnlyList<string> HardwareIds { get; set; } = new string[0];
        public uint DevInst { get; set; }
        public bool Present { get; set; }

        public bool IsUsbRelated { get; set; }
        public bool IsAdb { get; set; }
        public bool IsFastboot { get; set; }
        public bool IsCamera { get; set; }
        public bool IsMicrophone { get; set; }
        public bool IsMassStorage { get; set; }
        public bool IsHubOrController { get; set; }
        public bool IsCompositeParent { get; set; }
        public string MatchReason { get; set; }

        public string DisplayName
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(FriendlyName)) return FriendlyName;
                if (!string.IsNullOrWhiteSpace(Description)) return Description;
                if (!string.IsNullOrWhiteSpace(InstanceId)) return InstanceId;
                return "<unknown>";
            }
        }

        public string HardwareIdSummary
        {
            get { return HardwareIds == null ? string.Empty : string.Join(" | ", HardwareIds); }
        }

        public string SearchCorpus
        {
            get
            {
                return string.Join(" ",
                    new[]
                    {
                        InstanceId,
                        FriendlyName,
                        Description,
                        ClassName,
                        EnumeratorName,
                        ServiceName,
                        HardwareIdSummary
                    }.Where(v => !string.IsNullOrWhiteSpace(v))).ToLowerInvariant();
            }
        }

        public string Tags
        {
            get
            {
                var tags = new List<string>();
                tags.Add(Present ? "Present" : "Ghost");
                if (IsAdb) tags.Add("ADB");
                if (IsFastboot) tags.Add("Fastboot");
                if (IsCamera) tags.Add("Camera");
                if (IsMicrophone) tags.Add("Mic");
                if (IsMassStorage) tags.Add("MassStorage");
                if (IsHubOrController) tags.Add("Hub/Controller");
                if (IsCompositeParent) tags.Add("Composite");
                return string.Join(",", tags);
            }
        }
    }
}