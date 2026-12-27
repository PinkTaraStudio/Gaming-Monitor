using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace PinkTara.GamingMonitor.Services.Devices;

/// <summary>Reads only the cached G733 battery record from the local G HUB database.</summary>
internal static class GHubG733Battery
{
    internal readonly record struct Sample(int Percent,int Millivolts,DateTimeOffset Timestamp)
    {
        internal bool IsUsable(DateTimeOffset now,int liveMv) =>
            Percent is >=0 and <=100 && Millivolts is >=3000 and <=4500 &&
            Math.Abs(liveMv-Millivolts)<=130 &&
            now-Timestamp<=TimeSpan.FromMinutes(15) && Timestamp-now<=TimeSpan.FromSeconds(30);
    }

    private const int ReadOnly=1, Row=100, Integer=1, Text=3;
    private const string Sql="""
        SELECT json_extract(CAST(file AS TEXT), '$."battery/g733/percentage".percentage'),
               json_extract(CAST(file AS TEXT), '$."battery/g733/percentage".millivolts'),
               json_extract(CAST(file AS TEXT), '$."battery/g733/percentage".time')
        FROM data ORDER BY _id DESC LIMIT 1
        """;

    internal static Sample? Read(string database)
    {
        if(!File.Exists(database) || (File.Exists(database+"-wal") && !File.Exists(database+"-shm")))
            return null;

        IntPtr db=IntPtr.Zero, stmt=IntPtr.Zero;
        try
        {
            if(sqlite3_open_v2(database,out db,ReadOnly,IntPtr.Zero)!=0 ||
               sqlite3_prepare_v2(db,Sql,-1,out stmt,IntPtr.Zero)!=0 ||
               sqlite3_step(stmt)!=Row ||
               sqlite3_column_type(stmt,0)!=Integer || sqlite3_column_type(stmt,1)!=Integer ||
               sqlite3_column_type(stmt,2)!=Text)
                return null;
            var stamp=Marshal.PtrToStringUTF8(sqlite3_column_text(stmt,2));
            if(!DateTimeOffset.TryParse(stamp,CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out var time))
                return null;
            return new(sqlite3_column_int(stmt,0),sqlite3_column_int(stmt,1),time);
        }
        catch(DllNotFoundException){return null;}
        catch(EntryPointNotFoundException){return null;}
        finally
        {
            if(stmt!=IntPtr.Zero)sqlite3_finalize(stmt);
            if(db!=IntPtr.Zero)sqlite3_close(db);
        }
    }

    private const string Sqlite="winsqlite3.dll";
    [DllImport(Sqlite,CallingConvention=CallingConvention.Cdecl)]
    private static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string name,out IntPtr db,int flags,IntPtr vfs);
    [DllImport(Sqlite,CallingConvention=CallingConvention.Cdecl)]
    private static extern int sqlite3_prepare_v2(IntPtr db,[MarshalAs(UnmanagedType.LPUTF8Str)] string sql,int length,out IntPtr statement,IntPtr tail);
    [DllImport(Sqlite,CallingConvention=CallingConvention.Cdecl)]
    private static extern int sqlite3_step(IntPtr statement);
    [DllImport(Sqlite,CallingConvention=CallingConvention.Cdecl)]
    private static extern int sqlite3_column_type(IntPtr statement,int column);
    [DllImport(Sqlite,CallingConvention=CallingConvention.Cdecl)]
    private static extern int sqlite3_column_int(IntPtr statement,int column);
    [DllImport(Sqlite,CallingConvention=CallingConvention.Cdecl)]
    private static extern IntPtr sqlite3_column_text(IntPtr statement,int column);
    [DllImport(Sqlite,CallingConvention=CallingConvention.Cdecl)]
    private static extern int sqlite3_finalize(IntPtr statement);
    [DllImport(Sqlite,CallingConvention=CallingConvention.Cdecl)]
    private static extern int sqlite3_close(IntPtr db);
}