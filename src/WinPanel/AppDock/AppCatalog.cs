using System.IO;
using System.Runtime.InteropServices;

namespace WinPanel.AppDock;

/// <param name="Id">Its address in shell:AppsFolder. For many apps also their AppUserModelID.</param>
/// <param name="Program">The program it starts, or null for Store apps.</param>
/// <param name="Arguments">What the program is started with. Empty for most apps.</param>
public sealed record InstalledApp(string Id, string Name, string? Program, string Arguments);

/// <summary>Everything in the Start menu, with both classic and Store apps.</summary>
public sealed class AppCatalog
{
    public const string Explorer = "Microsoft.Windows.Explorer";

    private readonly Dictionary<string, InstalledApp> _byId = new(StringComparer.OrdinalIgnoreCase);
    private readonly ILookup<string, InstalledApp> _byProgram, _byName;

    private AppCatalog(IEnumerable<InstalledApp> apps)
    {
        foreach (var app in apps) _byId[app.Id] = app;
        _byProgram = _byId.Values.Where(app => app.Program is not null)
            .ToLookup(app => app.Program!, StringComparer.OrdinalIgnoreCase);
        _byName = _byId.Values.ToLookup(app => app.Name, StringComparer.CurrentCultureIgnoreCase);
    }

    public IReadOnlyCollection<InstalledApp> Apps => _byId.Values;

    public InstalledApp? Find(string id) => _byId.GetValueOrDefault(id);

    public InstalledApp? FindByName(string name) => _byName[name].FirstOrDefault();

    /// <summary>Finds the app that a window belongs to.</summary>
    /// <param name="id">The AppUserModelID of the window, if it has one.</param>
    /// <param name="names">What the program calls itself.</param>
    public InstalledApp? FindOwner(string? id, string? program, IReadOnlyList<string> names)
    {
        if (id is not null && Find(id) is { } exact) return exact;
        if (program is null) return null;
        if (Path.GetFileName(program).Equals("explorer.exe", StringComparison.OrdinalIgnoreCase)) return Find(Explorer);
        // Several shortcuts can start one program, such as one for its safe mode.
        return _byProgram[program].OrderBy(app => app.Arguments.Length > 0).ThenBy(app => app.Name.Length).FirstOrDefault()
            // Some apps start through an updater, so their shortcut has another program.
            ?? names.Select(FindByName).FirstOrDefault(app => app is not null);
    }

    /// <summary>Slow. Call it on another thread.</summary>
    public static AppCatalog Read()
    {
        var apps = new List<InstalledApp>();
        Guid folderId = new("1E87508D-89C2-42F0-8A7E-645A0F50CA58"), itemType = typeof(IShellItem2).GUID;
        Guid listItems = new("94F60519-2850-4924-AA5A-D15E84868039"), listType = typeof(IEnumShellItems).GUID;
        SHGetKnownFolderItem(ref folderId, 0, IntPtr.Zero, ref itemType, out var folder);
        folder.BindToHandler(IntPtr.Zero, ref listItems, ref listType, out object list);
        while (((IEnumShellItems)list).Next(1, out var item, out uint count) == 0 && count == 1)
        {
            const uint displayName = 0, idInFolder = 0x80018001;
            item.GetDisplayName(idInFolder, out string id);
            item.GetDisplayName(displayName, out string name);
            if (id.StartsWith("http", StringComparison.OrdinalIgnoreCase)) continue; // a web link, not an app
            string? program = Read(item, new("B9B4B3FC-2B51-4A42-B5D8-324146AFCF25"), 2);
            string? arguments = Read(item, new("436F2667-14E2-4FEB-B30A-146C53B5B674"), 100);
            apps.Add(new InstalledApp(id, name, program, arguments?.Trim() ?? ""));
        }
        return new AppCatalog(apps);

        static string? Read(IShellItem2 item, Guid set, int id)
        {
            var key = new PROPERTYKEY { Set = set, Id = id };
            return item.GetString(ref key, out string value) == 0 && value.Length > 0 ? value : null;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROPERTYKEY { public Guid Set; public int Id; }

    [ComImport, Guid("7E9FB0D3-919F-4307-AB2E-9B1860310C93"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem2
    {
        void BindToHandler(IntPtr context, ref Guid handler, ref Guid type,
            [MarshalAs(UnmanagedType.IUnknown)] out object result);
        void GetParent(out IntPtr parent);
        void GetDisplayName(uint form, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        void GetAttributes(uint mask, out uint attributes);
        void Compare(IntPtr other, uint hint, out int order);
        void GetPropertyStore(int flags, ref Guid type, out IntPtr store);
        void GetPropertyStoreWithCreateObject(int flags, IntPtr creator, ref Guid type, out IntPtr store);
        void GetPropertyStoreForKeys(IntPtr keys, uint count, int flags, ref Guid type, out IntPtr store);
        void GetPropertyDescriptionList(IntPtr key, ref Guid type, out IntPtr list);
        void Update(IntPtr context);
        void GetProperty(IntPtr key, IntPtr value);
        void GetCLSID(IntPtr key, out Guid value);
        void GetFileTime(IntPtr key, out long value);
        void GetInt32(IntPtr key, out int value);
        [PreserveSig] int GetString(ref PROPERTYKEY key, [MarshalAs(UnmanagedType.LPWStr)] out string value);
    }

    [ComImport, Guid("70629033-E363-4A28-A567-0DB78006E6D7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnumShellItems
    {
        [PreserveSig] int Next(uint wanted, out IShellItem2 item, out uint count);
    }

    [DllImport("shell32.dll", PreserveSig = false)]
    private static extern void SHGetKnownFolderItem(ref Guid folder, uint flags, IntPtr token, ref Guid type, out IShellItem2 item);
}
