using System;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace UsbDeepCleanTool.WinForms
{
    internal static class NativeMethods
    {
        internal static readonly IntPtr InvalidHandleValue = new IntPtr(-1);

        internal const uint DIGCF_ALLCLASSES = 0x00000004;
        internal const int ERROR_NO_MORE_ITEMS = 259;

        internal const uint SPDRP_DEVICEDESC = 0x00000000;
        internal const uint SPDRP_HARDWAREID = 0x00000001;
        internal const uint SPDRP_SERVICE = 0x00000004;
        internal const uint SPDRP_CLASS = 0x00000007;
        internal const uint SPDRP_FRIENDLYNAME = 0x0000000C;
        internal const uint SPDRP_ENUMERATOR_NAME = 0x00000016;

        internal const uint REG_SZ = 1;
        internal const uint REG_EXPAND_SZ = 2;
        internal const uint REG_MULTI_SZ = 7;

        internal const uint DN_PRESENT = 0x00000002;
        internal const uint CR_SUCCESS = 0x00000000;

        [StructLayout(LayoutKind.Sequential)]
        internal struct SP_DEVINFO_DATA
        {
            public uint cbSize;
            public Guid ClassGuid;
            public uint DevInst;
            public IntPtr Reserved;
        }

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern IntPtr SetupDiGetClassDevs(
            IntPtr classGuid,
            string enumerator,
            IntPtr hwndParent,
            uint flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetupDiEnumDeviceInfo(
            IntPtr deviceInfoSet,
            uint memberIndex,
            ref SP_DEVINFO_DATA deviceInfoData);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetupDiOpenDeviceInfo(
            IntPtr deviceInfoSet,
            string deviceInstanceId,
            IntPtr hwndParent,
            uint openFlags,
            ref SP_DEVINFO_DATA deviceInfoData);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetupDiGetDeviceInstanceId(
            IntPtr deviceInfoSet,
            ref SP_DEVINFO_DATA deviceInfoData,
            StringBuilder deviceInstanceId,
            int deviceInstanceIdSize,
            out int requiredSize);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetupDiGetDeviceRegistryProperty(
            IntPtr deviceInfoSet,
            ref SP_DEVINFO_DATA deviceInfoData,
            uint property,
            out uint propertyRegDataType,
            byte[] propertyBuffer,
            uint propertyBufferSize,
            out uint requiredSize);

        [DllImport("setupapi.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetupDiRemoveDevice(
            IntPtr deviceInfoSet,
            ref SP_DEVINFO_DATA deviceInfoData);

        [DllImport("setupapi.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        internal static extern uint CM_Locate_DevNode(
            out uint devInst,
            string deviceId,
            uint flags);

        [DllImport("cfgmgr32.dll")]
        internal static extern uint CM_Reenumerate_DevNode(uint devInst, uint flags);

        [DllImport("cfgmgr32.dll")]
        internal static extern uint CM_Get_DevNode_Status(
            out uint status,
            out uint problemNumber,
            uint devInst,
            uint flags);

        [DllImport("cfgmgr32.dll")]
        internal static extern uint CM_Get_Parent(
            out uint parentDevInst,
            uint devInst,
            uint flags);

        [DllImport("cfgmgr32.dll")]
        internal static extern uint CM_Get_Device_ID_Size(
            out uint len,
            uint devInst,
            uint flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        internal static extern uint CM_Get_Device_ID(
            uint devInst,
            StringBuilder buffer,
            int bufferLen,
            uint flags);

        internal static string GetDeviceInstanceIdString(IntPtr infoSet, ref SP_DEVINFO_DATA infoData)
        {
            var builder = new StringBuilder(1024);
            int requiredSize;

            if (SetupDiGetDeviceInstanceId(infoSet, ref infoData, builder, builder.Capacity, out requiredSize))
            {
                return builder.ToString();
            }

            if (requiredSize > builder.Capacity)
            {
                builder = new StringBuilder(requiredSize + 1);
                if (SetupDiGetDeviceInstanceId(infoSet, ref infoData, builder, builder.Capacity, out requiredSize))
                {
                    return builder.ToString();
                }
            }

            return string.Empty;
        }

        internal static string GetDeviceRegistryString(IntPtr infoSet, ref SP_DEVINFO_DATA infoData, uint property)
        {
            uint dataType;
            byte[] raw;
            if (!TryGetDeviceRegistryBytes(infoSet, ref infoData, property, out dataType, out raw))
            {
                return string.Empty;
            }

            if (dataType != REG_SZ && dataType != REG_EXPAND_SZ)
            {
                return string.Empty;
            }

            return DecodeUnicodeString(raw);
        }

        internal static string[] GetDeviceRegistryMultiString(IntPtr infoSet, ref SP_DEVINFO_DATA infoData, uint property)
        {
            uint dataType;
            byte[] raw;
            if (!TryGetDeviceRegistryBytes(infoSet, ref infoData, property, out dataType, out raw))
            {
                return new string[0];
            }

            if (dataType != REG_MULTI_SZ)
            {
                return new string[0];
            }

            return DecodeUnicodeMultiString(raw);
        }

        internal static string GetDeviceIdFromDevInst(uint devInst)
        {
            uint len;
            var cr = CM_Get_Device_ID_Size(out len, devInst, 0);
            if (cr != CR_SUCCESS)
            {
                return string.Empty;
            }

            var builder = new StringBuilder((int)len + 2);
            cr = CM_Get_Device_ID(devInst, builder, builder.Capacity, 0);
            return cr == CR_SUCCESS ? builder.ToString() : string.Empty;
        }

        internal static string DescribeWin32Error(int error)
        {
            return new Win32Exception(error).Message;
        }

        private static bool TryGetDeviceRegistryBytes(IntPtr infoSet, ref SP_DEVINFO_DATA infoData, uint property, out uint dataType, out byte[] buffer)
        {
            uint requiredSize;
            buffer = new byte[0];

            SetupDiGetDeviceRegistryProperty(infoSet, ref infoData, property, out dataType, null, 0, out requiredSize);
            if (requiredSize == 0)
            {
                return false;
            }

            buffer = new byte[requiredSize];
            return SetupDiGetDeviceRegistryProperty(infoSet, ref infoData, property, out dataType, buffer, (uint)buffer.Length, out requiredSize);
        }

        private static string DecodeUnicodeString(byte[] raw)
        {
            if (raw == null || raw.Length == 0)
            {
                return string.Empty;
            }

            return Encoding.Unicode.GetString(raw).TrimEnd('\0', ' ', '\r', '\n');
        }

        private static string[] DecodeUnicodeMultiString(byte[] raw)
        {
            if (raw == null || raw.Length == 0)
            {
                return new string[0];
            }

            return Encoding.Unicode.GetString(raw)
                .Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(v => v.Trim())
                .Where(v => !string.IsNullOrWhiteSpace(v))
                .ToArray();
        }
    }
}