using PinkTara.GamingMonitor.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using PinkTara.GamingMonitor.Models;

namespace PinkTara.GamingMonitor.Services.Devices;

internal sealed class ConnectionMonitor
{
    internal async Task<ConnectionSnapshot> ReadAsync()
    {
        var usb=Safe(ReadUsb);
        var displays=Safe(ReadDisplays);
        var bt=await ReadBluetoothAsync();
        return new(usb,displays,bt);
    }
    private static IReadOnlyList<ConnectionEntry>? Safe(Func<IReadOnlyList<ConnectionEntry>?> reader)
    {try{return reader();}catch {return null;}}

    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    private static extern uint CM_Get_Device_ID_List_SizeW(out uint length,string? filter,uint flags);
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    private static extern uint CM_Get_Device_ID_ListW(string? filter,[Out] char[] buffer,uint length,uint flags);
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    private static extern uint CM_Locate_DevNodeW(out uint node,string id,uint flags);
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    private static extern uint CM_Get_DevNode_Registry_PropertyW(uint node,uint prop,out uint type,[Out] byte[] value,ref uint length,uint flags);
    private static string? ReadRegistryName(uint node,uint property)
    {
        var bytes=new byte[2048];uint len=(uint)bytes.Length;
        if(CM_Get_DevNode_Registry_PropertyW(node,property,out uint type,bytes,ref len,0)!=0 || type!=1)return null;
        return Encoding.Unicode.GetString(bytes,0,(int)len).TrimEnd('\0').Trim();
    }
    internal static bool IsUsbProduct(string id)
    {
        if(!id.StartsWith("USB\\VID_",StringComparison.OrdinalIgnoreCase))return false;
        int end=id.IndexOf('\\',4);
        return end>4 && !id.AsSpan(4,end-4).Contains("&MI_",StringComparison.OrdinalIgnoreCase);
    }
    internal static IReadOnlyList<ConnectionEntry>? ReadUsb()
    {
        const uint Present=0x100;
        for(int attempt=0;attempt<2;attempt++)
        {
            if(CM_Get_Device_ID_List_SizeW(out uint n,null,Present)!=0 || n>1000000)return null;
            if(n<2)return Array.Empty<ConnectionEntry>();
            var buffer=new char[n];
            if(CM_Get_Device_ID_ListW(null,buffer,n,Present)!=0)continue;
            var rows=new List<ConnectionEntry>();
            foreach(string id in new string(buffer).Split('\0',StringSplitOptions.RemoveEmptyEntries).Where(IsUsbProduct).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if(CM_Locate_DevNodeW(out uint node,id,0)!=0)continue;
                // Friendly name first, then bus-reported description and generic fallback.
                var friendly=ReadRegistryName(node,0x0D);
                var description=ReadRegistryName(node,1);
                var name=!string.IsNullOrWhiteSpace(friendly)?friendly:description;
                rows.Add(new(string.IsNullOrWhiteSpace(name)?L.T("Dispositivo USB sin nombre"):name,""));
            }
            return rows.OrderBy(x=>x.Name,StringComparer.CurrentCultureIgnoreCase).ToArray();
        }
        return null;
    }

    [StructLayout(LayoutKind.Sequential)] private struct Luid{public uint Low;public int High;}
    [StructLayout(LayoutKind.Sequential)] private struct Source{public Luid Adapter;public uint Id,Mode,Flags;}
    [StructLayout(LayoutKind.Sequential)] private struct Target
    {
        public Luid Adapter; public uint Id,Mode;public int Technology;
        public uint Rotation,Scaling,Numerator,Denominator,ScanLine,Available,Flags;
    }
    [StructLayout(LayoutKind.Sequential)] private struct Path{public Source Source;public Target Target;public uint Flags;}
    // DISPLAYCONFIG_MODE_INFO has a 16-byte header and a 48-byte union.
    [StructLayout(LayoutKind.Explicit,Size=64)] private struct Mode{[FieldOffset(0)]public ulong Alignment;}
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] private struct TargetName
    {
        public uint Type,Size;public Luid Adapter;public uint Id,Flags;public int Technology;
        public ushort Vendor,Product;public uint Connector;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string DevicePath;
    }
    [DllImport("user32.dll")]private static extern int GetDisplayConfigBufferSizes(uint flags,out uint paths,out uint modes);
    [DllImport("user32.dll")]private static extern int QueryDisplayConfig(uint flags,ref uint paths,[Out] Path[] path,ref uint modes,[Out] Mode[] mode,IntPtr topology);
    [DllImport("user32.dll")]private static extern int DisplayConfigGetDeviceInfo(ref TargetName name);
    internal static string ConnectorName(int type)=>type switch
    {
        0=>"VGA",4=>"DVI",5=>"HDMI",6=>"LVDS",10=>"DisplayPort",11=>L.T("DisplayPort interno"),
        15=>"Miracast",16 or 17=>L.T("Pantalla indirecta"),18=>L.T("DisplayPort por USB"),
        unchecked((int)0x80000000)=>L.T("Interna"),_=>L.T("Conexión no identificada")
    };
    internal static IReadOnlyList<ConnectionEntry>? ReadDisplays()
    {
        const uint Active=2;
        for(int attempt=0;attempt<3;attempt++)
        {
            if(GetDisplayConfigBufferSizes(Active,out uint paths,out uint modes)!=0||paths>256||modes>512)return null;
            if(paths==0)return Array.Empty<ConnectionEntry>();
            var ps=new Path[paths];var ms=new Mode[modes];
            int result=QueryDisplayConfig(Active,ref paths,ps,ref modes,ms,IntPtr.Zero);
            if(result==122)continue;
            if(result!=0)return null;
            var list=new List<ConnectionEntry>();var seen=new HashSet<(int,uint,uint)>();
            for(int i=0;i<paths;i++)
            {
                var t=ps[i].Target;
                if(!seen.Add((t.Adapter.High,t.Adapter.Low,t.Id)))continue;
                var info=new TargetName {Type=2,Size=(uint)Marshal.SizeOf<TargetName>(),Adapter=t.Adapter,Id=t.Id};
                string? friendly=DisplayConfigGetDeviceInfo(ref info)==0?info.Name:null;
                list.Add(new(string.IsNullOrWhiteSpace(friendly)?L.F($"Pantalla {list.Count+1}"):friendly,ConnectorName(t.Technology)));
            }
            return list;
        }
        return null;
    }

    internal static async Task<IReadOnlyList<ConnectionEntry>?> ReadBluetoothAsync()
    {
        const string address="System.Devices.Aep.DeviceAddress";
        try
        {
            var seen=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            var classic=BluetoothDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected);
            var le=BluetoothLEDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected);
            var results=await DeviceInformation.FindAllAsync($"({classic}) OR ({le})",new[]{address},DeviceInformationKind.AssociationEndpoint)
                .AsTask().WaitAsync(TimeSpan.FromSeconds(4));
            foreach(var item in results)
            {
                var key=item.Properties.TryGetValue(address,out var raw) && raw is string value && !string.IsNullOrWhiteSpace(value)
                    ? new string(value.Where(Uri.IsHexDigit).ToArray()) : item.Id;
                string name=string.IsNullOrWhiteSpace(item.Name)?L.T("Bluetooth sin nombre"):item.Name;
                if(!seen.TryGetValue(key,out var old)||old==L.T("Bluetooth sin nombre"))seen[key]=name;
            }
            return seen.Values.OrderBy(x=>x,StringComparer.CurrentCultureIgnoreCase).Select(x=>new ConnectionEntry(x,"")).ToArray();
        }
        catch{return null;}
    }
}