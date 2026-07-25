using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace UsbDeepCleanTool.WinForms
{
    internal sealed class RegistryCleanResult
    {
        public int DeletedKeyCount { get; set; }
        public int DeletedValueCount { get; set; }
        public List<string> Messages { get; } = new List<string>();
        public bool AnyChange => DeletedKeyCount > 0 || DeletedValueCount > 0;
    }

    internal sealed class UsbRegistryDeepCleaner
    {
        public RegistryCleanResult Clean(UsbDeviceInfo device, bool deep)
        {
            var result = new RegistryCleanResult();

            if (device == null || string.IsNullOrWhiteSpace(device.InstanceId))
            {
                result.Messages.Add("实例 ID 为空，跳过注册表清理。");
                return result;
            }

            var tokens = BuildTokens(device);

            DeleteExactEnumKey(device.InstanceId, result);
            DeleteMatchingKeys(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceClasses", tokens, result);
            DeleteMatchingKeys(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Enum\SWD\WPDBUSENUM", tokens, result);

            if (deep)
            {
                DeleteUsbFlags(tokens, result);

                if (device.IsMassStorage)
                {
                    DeleteMountedDevices(tokens, result);
                    DeleteMatchingKeys(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\MountPoints2", tokens, result);
                }
            }

            if (!result.AnyChange && result.Messages.Count == 0)
            {
                result.Messages.Add("未命中可删除的注册表残留。");
            }

            return result;
        }

        private static void DeleteExactEnumKey(string instanceId, RegistryCleanResult result)
        {
            var parts = instanceId.Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3)
            {
                result.Messages.Add("Enum 路径结构不足，跳过精确删除。");
                return;
            }

            var parentPath = @"SYSTEM\CurrentControlSet\Enum\" + string.Join("\\", parts.Take(parts.Length - 1));
            var leaf = parts[parts.Length - 1];

            using (var parent = Registry.LocalMachine.OpenSubKey(parentPath, true))
            {
                if (parent == null)
                {
                    result.Messages.Add(@"未找到 HKLM\" + parentPath);
                    return;
                }

                var exists = parent.GetSubKeyNames().Any(n => string.Equals(n, leaf, StringComparison.OrdinalIgnoreCase));
                if (!exists)
                {
                    result.Messages.Add(@"Enum 不存在 HKLM\" + parentPath + "\\" + leaf);
                    return;
                }

                parent.DeleteSubKeyTree(leaf, false);
                result.DeletedKeyCount++;
                result.Messages.Add(@"已删 HKLM\" + parentPath + "\\" + leaf);
            }
        }

        private static void DeleteUsbFlags(IReadOnlyCollection<string> tokens, RegistryCleanResult result)
        {
            using (var root = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\UsbFlags", true))
            {
                if (root == null) return;

                foreach (var name in root.GetSubKeyNames().ToArray())
                {
                    var lower = name.ToLowerInvariant();
                    if (!tokens.Any(t => lower.Contains(t))) continue;

                    try
                    {
                        root.DeleteSubKeyTree(name, false);
                        result.DeletedKeyCount++;
                        result.Messages.Add(@"已删 HKLM\SYSTEM\CurrentControlSet\Control\UsbFlags\" + name);
                    }
                    catch (Exception ex)
                    {
                        result.Messages.Add(@"删 UsbFlags 失败 " + name + " | " + ex.Message);
                    }
                }
            }
        }

        private static void DeleteMountedDevices(IReadOnlyCollection<string> tokens, RegistryCleanResult result)
        {
            using (var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\MountedDevices", true))
            {
                if (key == null) return;

                foreach (var valueName in key.GetValueNames().ToArray())
                {
                    try
                    {
                        var value = key.GetValue(valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                        if (!ValueMatchesTokens(valueName, value, tokens)) continue;

                        key.DeleteValue(valueName, false);
                        result.DeletedValueCount++;
                        result.Messages.Add(@"已删 HKLM\SYSTEM\MountedDevices\" + valueName);
                    }
                    catch (Exception ex)
                    {
                        result.Messages.Add(@"删 MountedDevices 失败 " + valueName + " | " + ex.Message);
                    }
                }
            }
        }

        private static void DeleteMatchingKeys(RegistryKey hive, string rootPath, IReadOnlyCollection<string> tokens, RegistryCleanResult result)
        {
            try
            {
                using (var root = hive.OpenSubKey(rootPath, true))
                {
                    if (root == null) return;
                    DeleteMatchingKeysRecursive(root, rootPath, tokens, result);
                }
            }
            catch (UnauthorizedAccessException ex)
            {
                result.Messages.Add("打开注册表根路径失败 " + rootPath + " | " + ex.Message);
            }
            catch (System.Security.SecurityException ex)
            {
                result.Messages.Add("打开注册表根路径被拒绝 " + rootPath + " | " + ex.Message);
            }
        }

        private static void DeleteMatchingKeysRecursive(RegistryKey parent, string relativePath, IReadOnlyCollection<string> tokens, RegistryCleanResult result)
        {
            foreach (var child in parent.GetSubKeyNames().ToArray())
            {
                var childPath = relativePath + "\\" + child;
                var matchText = childPath.ToLowerInvariant();

                if (tokens.Any(t => matchText.Contains(t)))
                {
                    try
                    {
                        parent.DeleteSubKeyTree(child, false);
                        result.DeletedKeyCount++;
                        result.Messages.Add("已删 " + childPath);
                    }
                    catch (Exception ex)
                    {
                        result.Messages.Add("删键失败 " + childPath + " | " + ex.Message);
                    }

                    continue;
                }

                try
                {
                    using (var sub = parent.OpenSubKey(child, true))
                    {
                        if (sub != null)
                        {
                            DeleteMatchingKeysRecursive(sub, childPath, tokens, result);
                        }
                    }
                }
                catch (UnauthorizedAccessException ex)
                {
                    result.Messages.Add("跳过受保护注册表键 " + childPath + " | " + ex.Message);
                }
                catch (System.Security.SecurityException ex)
                {
                    result.Messages.Add("跳过无权限注册表键 " + childPath + " | " + ex.Message);
                }
            }
        }

        private static bool ValueMatchesTokens(string valueName, object value, IReadOnlyCollection<string> tokens)
        {
            var name = (valueName ?? string.Empty).ToLowerInvariant();
            if (tokens.Any(t => name.Contains(t))) return true;

            var stringValue = value as string;
            if (stringValue != null)
            {
                var s = stringValue.ToLowerInvariant();
                return tokens.Any(t => s.Contains(t));
            }

            var bytes = value as byte[];
            if (bytes != null)
            {
                var unicode = SafeDecodeUnicode(bytes);
                var ascii = SafeDecodeAscii(bytes);
                return tokens.Any(t =>
                    unicode.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    ascii.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0);
            }

            return false;
        }

        private static string SafeDecodeUnicode(byte[] data)
        {
            try { return Encoding.Unicode.GetString(data).ToLowerInvariant(); }
            catch { return string.Empty; }
        }

        private static string SafeDecodeAscii(byte[] data)
        {
            try { return Encoding.ASCII.GetString(data).ToLowerInvariant(); }
            catch { return string.Empty; }
        }

        private static IReadOnlyCollection<string> BuildTokens(UsbDeviceInfo device)
        {
            var tokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            Action<string, int> add = (s, minLen) =>
            {
                if (!string.IsNullOrWhiteSpace(s))
                {
                    s = s.Trim().ToLowerInvariant();
                    if (s.Length >= minLen)
                    {
                        tokens.Add(s);
                    }
                }
            };

            add(device.InstanceId.Replace("\\", "#"), 6);
            add(device.InstanceId.ToLowerInvariant(), 6);

            var splitters = new[] { '\\', '#', '&', '_', '{', '}', '-', ';' };
            foreach (var p in device.InstanceId.Split(splitters, StringSplitOptions.RemoveEmptyEntries))
            {
                add(p, 5);
            }

            foreach (var hwid in device.HardwareIds ?? new string[0])
            {
                foreach (var p in hwid.Split(splitters, StringSplitOptions.RemoveEmptyEntries))
                {
                    add(p, 5);
                }
            }

            return tokens.ToList();
        }
    }
}