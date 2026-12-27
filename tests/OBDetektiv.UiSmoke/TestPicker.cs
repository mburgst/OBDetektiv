using System.Reflection;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Platform.Storage;
using OBDetektiv.Core;

// The headless test application supplies only file-picker responses. File I/O is real.
// Avalonia's storage interfaces are restricted to framework implementations, so use
// .NET's mocking proxy for these calls and fail on unexpected interactions.
internal sealed class TestPicker : IStorageProviderFactory
{
    private readonly Queue<string> _next = new();
    public int Requests { get; private set; }
    internal const string NonLocalItem = "fixture://picker/virtual.json";
    internal bool Unavailable { get; set; }
    private string[]? _multiple;

    public void SelectGroup(params string[] paths)
    {
        if (_multiple != null || _next.Count != 0) throw new InvalidOperationException("Previous group not consumed.");
        _multiple=paths;
    }

    public Action? BeforeOpen { get; set; }
    private IReadOnlyList<IStorageFile> ForOpen()
    {
        var onOpen = BeforeOpen;
        BeforeOpen = null;
        onOpen?.Invoke();
        if (_multiple is { } group)
        {
            _multiple=null;
            return group.Select(Selected).ToArray();
        }
        return _next.TryDequeue(out var path) ? [Selected(path)] : [];
    }
    private string Track(string name)
    {
        if (name is "OpenFilePickerAsync" or "SaveFilePickerAsync") Requests++;
        return name;
    }

    public void Select(params string[] paths)
    {
        if (_next.Count != 0) throw new InvalidOperationException("Previous selection not consumed.");
        foreach (var path in paths) _next.Enqueue(path);
    }

    public IStorageProvider CreateProvider(TopLevel topLevel) => PickerProxy.Mock<IStorageProvider>(name => Track(name) switch
    {
        "get_CanOpen" or "get_CanSave" => !Unavailable,
        "OpenFilePickerAsync" => Task.FromResult(ForOpen()),
        "SaveFilePickerAsync" => Task.FromResult(ForSave()),
        _ => throw new NotSupportedException(name)
    });

    public Action? BeforeSave { get; set; }
    private IStorageFile? ForSave()
    {
        if (!_next.TryDequeue(out var path)) return null;
        if (path == NonLocalItem && AppPaths.IsOverridden) return Selected(path);
        if (!AppPaths.IsOverridden || !Path.GetFullPath(path).StartsWith(AppPaths.Root + Path.DirectorySeparatorChar))
            throw new InvalidOperationException("Cannot save outside the temporary UI fixture.");
        var onSave = BeforeSave;
        BeforeSave = null;
        onSave?.Invoke();
        return Selected(path);
    }

    private static IStorageFile Selected(string path) => PickerProxy.Mock<IStorageFile>(name => name switch
    {
        "get_Path" => new Uri(path),
        "get_Name" => Path.GetFileName(path),
        "Dispose" => null,
        _ => throw new NotSupportedException(name)
    });
}

public class PickerProxy : DispatchProxy
{
    private Func<string, object?> _answer = null!;
    internal static T Mock<T>(Func<string, object?> answer) where T : class
    {
        var proxy = Create<T, PickerProxy>();
        ((PickerProxy)(object)proxy)._answer = answer;
        return proxy;
    }
    protected override object? Invoke(MethodInfo? method, object?[]? args) => _answer(method!.Name);
}
