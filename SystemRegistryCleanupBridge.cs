using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Principal;
using System.Threading;

namespace UsbDeepCleanTool.WinForms
{
    [DataContract]
    internal sealed class SystemCleanupRequest
    {
        [DataMember(Order = 1)]
        public string JobId { get; set; }

        [DataMember(Order = 2)]
        public bool Deep { get; set; }

        [DataMember(Order = 3)]
        public List<SystemCleanupDevice> Devices { get; set; } = new List<SystemCleanupDevice>();
    }

    [DataContract]
    internal sealed class SystemCleanupDevice
    {
        [DataMember(Order = 1)]
        public string InstanceId { get; set; }

        [DataMember(Order = 2)]
        public bool IsMassStorage { get; set; }

        [DataMember(Order = 3)]
        public List<string> HardwareIds { get; set; } = new List<string>();
    }

    [DataContract]
    internal sealed class SystemCleanupResponse
    {
        [DataMember(Order = 1)]
        public string JobId { get; set; }

        [DataMember(Order = 2)]
        public bool Success { get; set; }

        [DataMember(Order = 3)]
        public bool IsSystem { get; set; }

        [DataMember(Order = 4)]
        public int DeletedKeyCount { get; set; }

        [DataMember(Order = 5)]
        public int DeletedValueCount { get; set; }

        [DataMember(Order = 6)]
        public int ErrorCount { get; set; }

        [DataMember(Order = 7)]
        public List<string> Messages { get; set; } = new List<string>();
    }

    internal static class SelfSystemRegistryCleanupRunner
    {
        public static SystemCleanupResponse Run(IEnumerable<CleanupPlanItem> candidates, bool deep)
        {
            var response = new SystemCleanupResponse();

            try
            {
                var items = (candidates ?? Enumerable.Empty<CleanupPlanItem>())
                    .Where(c => c?.Device != null && !string.IsNullOrWhiteSpace(c.Device.InstanceId))
                    .Select(c => new SystemCleanupDevice
                    {
                        InstanceId = c.Device.InstanceId,
                        IsMassStorage = c.Device.IsMassStorage,
                        HardwareIds = (c.Device.HardwareIds ?? new string[0]).ToList()
                    })
                    .ToList();

                if (items.Count == 0)
                {
                    response.Messages.Add("没有可执行 SYSTEM 清理的候选项。");
                    response.Success = true;
                    return response;
                }

                var jobId = "usb_" + Guid.NewGuid().ToString("N");
                var tempDir = Path.Combine(Path.GetTempPath(), "UsbDeepCleanTool");
                Directory.CreateDirectory(tempDir);

                var requestPath = Path.Combine(tempDir, jobId + ".request.json");
                var responsePath = Path.Combine(tempDir, jobId + ".response.json");
                var commandPath = Path.Combine(tempDir, jobId + ".cmd");

                var request = new SystemCleanupRequest
                {
                    JobId = jobId,
                    Deep = deep,
                    Devices = items
                };

                WriteJson(requestPath, request);

                var exePath = Process.GetCurrentProcess().MainModule.FileName;
                var taskName = "UsbDeepCleanTool_" + jobId;
                var startTime = DateTime.Now.AddMinutes(1).ToString("HH:mm");

                File.WriteAllText(
                    commandPath,
                    "@echo off" + Environment.NewLine +
                    "\"" + exePath + "\" --system-reg-clean --request \"" + requestPath + "\" --response \"" + responsePath + "\"" + Environment.NewLine,
                    System.Text.Encoding.ASCII);

                ExecuteSchtasks($"/Create /TN \"{taskName}\" /SC ONCE /ST {startTime} /RU SYSTEM /RL HIGHEST /F /TR \"cmd.exe /c \\\"{commandPath}\\\"\"");
                ExecuteSchtasks($"/Run /TN \"{taskName}\"");

                var timeout = DateTime.Now.AddMinutes(2);
                while (DateTime.Now < timeout)
                {
                    if (File.Exists(responsePath))
                    {
                        response = ReadJson<SystemCleanupResponse>(responsePath) ?? new SystemCleanupResponse();
                        break;
                    }

                    Thread.Sleep(500);
                }

                if (!File.Exists(responsePath))
                {
                    response.Messages.Add("等待 SYSTEM 清理结果超时。");
                    response.ErrorCount++;
                    response.Success = false;
                }

                TryDeleteTask(taskName);
                TryDeleteFile(requestPath);
                TryDeleteFile(responsePath);
                TryDeleteFile(commandPath);

                return response;
            }
            catch (Exception ex)
            {
                response.Messages.Add("启动 SYSTEM 清理失败: " + ex.Message);
                response.ErrorCount++;
                response.Success = false;
                return response;
            }
        }

        public static bool TryHandleSystemCleanupMode(string[] args)
        {
            if (args == null || args.Length == 0)
            {
                return false;
            }

            if (!args.Any(a => string.Equals(a, "--system-reg-clean", StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            string requestPath = null;
            string responsePath = null;

            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], "--request", StringComparison.OrdinalIgnoreCase))
                {
                    requestPath = args[i + 1];
                }
                else if (string.Equals(args[i], "--response", StringComparison.OrdinalIgnoreCase))
                {
                    responsePath = args[i + 1];
                }
            }

            var response = new SystemCleanupResponse
            {
                Success = false,
                IsSystem = IsRunningAsSystem()
            };

            try
            {
                if (string.IsNullOrWhiteSpace(requestPath) || string.IsNullOrWhiteSpace(responsePath))
                {
                    response.Messages.Add("缺少 request/response 参数。");
                    WriteJson(responsePath, response);
                    return true;
                }

                if (!File.Exists(requestPath))
                {
                    response.Messages.Add("请求文件不存在: " + requestPath);
                    WriteJson(responsePath, response);
                    return true;
                }

                var request = ReadJson<SystemCleanupRequest>(requestPath);
                response.JobId = request?.JobId;

                if (!response.IsSystem)
                {
                    response.Messages.Add("当前进程不是 SYSTEM，拒绝执行。");
                    WriteJson(responsePath, response);
                    return true;
                }

                if (request == null || request.Devices == null || request.Devices.Count == 0)
                {
                    response.Messages.Add("请求中没有设备。");
                    WriteJson(responsePath, response);
                    return true;
                }

                var cleaner = new UsbRegistryDeepCleaner();

                foreach (var device in request.Devices)
                {
                    response.Messages.Add("开始处理: " + device.InstanceId);

                    var usbDevice = new UsbDeviceInfo
                    {
                        InstanceId = device.InstanceId,
                        IsMassStorage = device.IsMassStorage,
                        HardwareIds = device.HardwareIds?.ToArray() ?? new string[0]
                    };

                    var itemResult = cleaner.Clean(usbDevice, request.Deep);
                    response.DeletedKeyCount += itemResult.DeletedKeyCount;
                    response.DeletedValueCount += itemResult.DeletedValueCount;

                    foreach (var line in itemResult.Messages)
                    {
                        response.Messages.Add("  " + line);
                    }
                }

                response.Success = true;
                WriteJson(responsePath, response);
                return true;
            }
            catch (Exception ex)
            {
                response.Messages.Add("SYSTEM 清理异常: " + ex.Message);
                response.ErrorCount++;
                response.Success = false;

                if (!string.IsNullOrWhiteSpace(responsePath))
                {
                    WriteJson(responsePath, response);
                }

                return true;
            }
        }

        private static bool IsRunningAsSystem()
        {
            using (var identity = WindowsIdentity.GetCurrent())
            {
                return identity.User != null && identity.User.IsWellKnown(WellKnownSidType.LocalSystemSid);
            }
        }

        private static void ExecuteSchtasks(string arguments)
        {
            using (var process = new Process())
            {
                process.StartInfo.FileName = "schtasks.exe";
                process.StartInfo.Arguments = arguments;
                process.StartInfo.CreateNoWindow = true;
                process.StartInfo.UseShellExecute = false;
                process.StartInfo.RedirectStandardOutput = true;
                process.StartInfo.RedirectStandardError = true;
                process.Start();

                var stdout = process.StandardOutput.ReadToEnd();
                var stderr = process.StandardError.ReadToEnd();
                process.WaitForExit();

                if (process.ExitCode != 0)
                {
                    throw new InvalidOperationException(
                        "schtasks 执行失败: " +
                        (string.IsNullOrWhiteSpace(stderr) ? stdout : stderr));
                }
            }
        }

        private static void TryDeleteTask(string taskName)
        {
            try
            {
                ExecuteSchtasks($"/Delete /TN \"{taskName}\" /F");
            }
            catch
            {
            }
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
            }
        }

        private static T ReadJson<T>(string path)
        {
            using (var stream = File.OpenRead(path))
            {
                var serializer = new DataContractJsonSerializer(typeof(T));
                return (T)serializer.ReadObject(stream);
            }
        }

        private static void WriteJson<T>(string path, T value)
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            using (var stream = File.Create(path))
            {
                var serializer = new DataContractJsonSerializer(typeof(T));
                serializer.WriteObject(stream, value);
            }
        }
    }
}