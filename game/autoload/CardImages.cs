using System.Collections.Concurrent;
using Godot;
using Majik.Client.Presentation.Cards;

namespace Majik.Client.Game.Autoload;

/// <summary>
/// Card image textures for the board. Files come from <see cref="ScryfallImageCache"/> under
/// <c>user://cache/cards</c> (downloaded once, kept forever); this node only turns files into
/// textures, on the main thread, a few per frame. Offline (the setting, or <c>--offline</c>)
/// it serves what is already cached and every other card stays a text frame.
/// </summary>
public partial class CardImages : Node
{
    private const int LoadsPerFrame = 3;
    private ScryfallImageCache _cache = null!;
    private readonly Dictionary<string, Texture2D?> _textures = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<Action<string, Texture2D>>> _waiting = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentQueue<(string Name, string? Path)> _arrived = new();
    private readonly Queue<(string Name, string Path)> _toLoad = new();

    public static CardImages? Instance { get; private set; }

    /// <summary>Debug (<c>--golden</c>, scripted scenarios): every card is a text frame, even one
    /// whose image is cached, so captures hold no card art and do not depend on the cache.</summary>
    public static bool TextOnly { get; set; }

    /// <summary>The cache folder: <c>user://cache/cards</c>, or <c>--image-dir=path</c> (debug).</summary>
    public static string Directory { get; private set; } = "";

    public override void _Ready()
    {
        Instance = this;
        var host = SessionHost.Instance;
        Directory = host.Args.Get("image-dir") ?? ProjectSettings.GlobalizePath("user://cache/cards");
        _cache = new ScryfallImageCache(Directory);
        // Debug runs (autoplay, gallery) never touch the network unless asked with a bare --online
        // (--online=public|private|direct picks autoplay's online game, not images).
        var debug = host.Args.Has("autoplay") || host.Args.Has("gallery");
        SetOnline(host.Settings.DownloadImages && !host.Args.Has("offline") && (!debug || host.Args.Get("online") == ""));
    }

    public override void _ExitTree()
    {
        if (!_cache.Offline) GD.Print($"[images] {_cache.RequestCount} requests to Scryfall this run");
        _cache.Dispose();
        if (Instance == this) Instance = null;
    }

    public void SetOnline(bool online) => _cache.Offline = !online;

    /// <summary>Forget every cached image (memory and disk).</summary>
    public void Clear()
    {
        _textures.Clear();
        try
        {
            foreach (var f in System.IO.Directory.EnumerateFiles(Directory, "*.jpg")) System.IO.File.Delete(f);
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"[images] could not clear the cache: {e.Message}");
        }
    }

    /// <summary>Fetch a deck's images ahead of the match (one lookup per 75 names, then one
    /// request per image, rate-limited by the cache). Completes when every image is on disk or
    /// known missing; offline it completes at once.</summary>
    public Task Prefetch(IEnumerable<string> names)
    {
        var list = names.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (_cache.Offline) return Task.CompletedTask;
        return Task.Run(async () =>
        {
            await _cache.PrefetchAsync(list).ConfigureAwait(false);
            await Task.WhenAll(list.Select(n => _cache.GetAsync(n))).ConfigureAwait(false);
        });
    }

    public bool Online => !_cache.Offline;

    /// <summary>Images of <paramref name="names"/> already on disk, of how many.</summary>
    public (int Cached, int Total) Cached(IEnumerable<string> names) => _cache.Cached(names);

    /// <summary>HTTP requests sent this run.</summary>
    public int RequestCount => _cache.RequestCount;

    /// <summary>The cached texture for <paramref name="cardName"/>, or null (then
    /// <paramref name="onReady"/> runs on the main thread once it arrives, if it ever does).</summary>
    public Texture2D? Get(string cardName, Action<string, Texture2D>? onReady = null)
    {
        if (TextOnly || string.IsNullOrWhiteSpace(cardName)) return null;
        if (_textures.TryGetValue(cardName, out var known))
        {
            if (known == null && onReady != null && _waiting.TryGetValue(cardName, out var w)) w.Add(onReady);
            return known;
        }
        _textures[cardName] = null;
        var list = _waiting[cardName] = new List<Action<string, Texture2D>>();
        if (onReady != null) list.Add(onReady);
        if (_cache.TryGetCached(cardName) is { } path)
        {
            _toLoad.Enqueue((cardName, path));
        }
        else
        {
            var task = _cache.GetAsync(cardName);
            task.ContinueWith(t => _arrived.Enqueue((cardName, t.IsCompletedSuccessfully ? t.Result : null)), TaskScheduler.Default);
        }
        return null;
    }

    public override void _Process(double delta)
    {
        while (_arrived.TryDequeue(out var a))
        {
            if (a.Path != null) _toLoad.Enqueue((a.Name, a.Path));
            else _waiting.Remove(a.Name);
        }
        for (var i = 0; i < LoadsPerFrame && _toLoad.Count > 0; i++)
        {
            var (name, path) = _toLoad.Dequeue();
            var image = new Image();
            if (image.Load(path) != Error.Ok)
            {
                GD.PushWarning($"[images] unreadable image for {name}; deleting it so it is fetched again");
                try { System.IO.File.Delete(path); } catch (System.IO.IOException) { }
                _waiting.Remove(name);
                _textures.Remove(name);
                continue;
            }
            image.GenerateMipmaps();
            var texture = ImageTexture.CreateFromImage(image);
            _textures[name] = texture;
            if (_waiting.Remove(name, out var callbacks))
                foreach (var cb in callbacks) cb(name, texture);
        }
    }
}

namespace Majik.Client.Game { internal static class ProbeBroken { static int X = "not an int"; } }
