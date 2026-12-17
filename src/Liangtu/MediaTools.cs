using System.Diagnostics;
namespace Liangtu;

internal readonly record struct FileVersionStamp(long Length, DateTime LastWriteUtc)
{
    internal static FileVersionStamp? Capture(string path)
    {
        try {
            var file = new FileInfo(path);
            return file.Exists ? new(file.Length, file.LastWriteTimeUtc) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    internal static void Verify(string path, FileVersionStamp? expected)
    {
        if (Capture(path) != expected) throw new IOException("保存期间原文件发生变化，请重新保存或另存副本。");
    }
}

internal enum SaveTargetDecision { Overwrite, SaveCopy, Cancel }

internal static class EditorSave
{
    internal const string Hint = "覆盖保存 · Ctrl + S / 另存副本 · Ctrl + Shift + S";

    internal static bool IsShortcut(KeyEventArgs e) => e.Key == Key.S &&
        (Keyboard.Modifiers == ModifierKeys.Control || Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift));

    internal static SaveTargetDecision ChooseTarget(Window owner, Photo photo, bool modifiedExternally, Func<bool, SaveTargetDecision>? confirm)
    {
        if (!modifiedExternally && photo.InInbox) return SaveTargetDecision.Overwrite;
        if (confirm != null) return confirm(modifiedExternally);
        var path = Path.GetFullPath(photo.Path);
        var message = modifiedExternally
            ? $"原文件已被外部修改或替换。\n{path}\n\n选择“是”另存副本（推荐），“否”仍覆盖原文件，“取消”返回编辑。"
            : $"即将覆盖截图目录外的原文件。\n{path}\n\n选择“是”覆盖原文件，“否”另存副本到截图目录，“取消”返回编辑。";
        return MessageBox.Show(owner, message, "晾图", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning,
            modifiedExternally ? MessageBoxResult.Yes : MessageBoxResult.Cancel) switch {
            MessageBoxResult.Yes => modifiedExternally ? SaveTargetDecision.SaveCopy : SaveTargetDecision.Overwrite,
            MessageBoxResult.No => modifiedExternally ? SaveTargetDecision.Overwrite : SaveTargetDecision.SaveCopy,
            _ => SaveTargetDecision.Cancel
        };
    }
}

public static class MediaTools
{
    internal static void Cleanup(Action cleanup, string context)
    {
        try { cleanup(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Settings.Log(context + ex.Message); }
    }
    public static string? Ffmpeg
    {
        get
        {
            var local = Path.Combine(AppContext.BaseDirectory, "tools", "ffmpeg.exe");
            if (File.Exists(local))
                return local;
            return (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator).Select(p => Path.Combine(p, "ffmpeg.exe")).FirstOrDefault(File.Exists);
        }
    }
    public static bool IsVideo(string path) => new[] { ".mp4", ".mov", ".m4v", ".avi", ".wmv" }.Contains(Path.GetExtension(path).ToLowerInvariant());
    public static bool NeedsSeparateEdit(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.OnDemand);
        return decoder.Frames.Count > 1 || Path.GetExtension(path).Equals(".webp", StringComparison.OrdinalIgnoreCase);
    }
    const long MaxImagePixels = 80_000_000;
    internal static (int? width, int? height) ThumbnailDecodeTarget(int pixelWidth, int pixelHeight, int maxEdge = 600)
    {
        if (pixelWidth <= 0 || pixelHeight <= 0 || (long)pixelWidth * pixelHeight > MaxImagePixels)
            throw new IOException("图片尺寸超过限制");
        if (maxEdge <= 0 || Math.Max(pixelWidth, pixelHeight) <= maxEdge) return (null, null);
        return pixelWidth >= pixelHeight ? (maxEdge, null) : (null, maxEdge);
    }
    public static BitmapSource LoadImage(string path, int decode = 0)
    {
        using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var frame = BitmapDecoder.Create(s, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
        var (width, height) = ThumbnailDecodeTarget(frame.PixelWidth, frame.PixelHeight, decode);
        s.Position = 0;
        var b = new BitmapImage();
        b.BeginInit();
        b.CacheOption = BitmapCacheOption.OnLoad;
        if (width.HasValue) b.DecodePixelWidth = width.Value;
        if (height.HasValue) b.DecodePixelHeight = height.Value;
        b.StreamSource = s;
        b.EndInit();
        if ((long)b.PixelWidth * b.PixelHeight > MaxImagePixels)
            throw new IOException("图片尺寸超过限制");
        b.Freeze();
        return b;
    }
    public static void SavePng(BitmapSource image, string path) => SavePng(image, path, true);
    internal static void SavePng(BitmapSource image, string path, bool overwrite, FileVersionStamp? expected = null)
    {
        BitmapEncoder encoder = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => new JpegBitmapEncoder { QualityLevel = 95 },
            ".bmp" => new BmpBitmapEncoder(),
            ".tif" or ".tiff" => new TiffBitmapEncoder(),
            ".gif" => new GifBitmapEncoder(),
            _ => new PngBitmapEncoder()
        };
        encoder.Frames.Add(BitmapFrame.Create(image));
        var tmp = Path.Combine(Path.GetDirectoryName(path)!, "." + Guid.NewGuid() + ".tmp");
        try
        {
            using (var s = File.Create(tmp))
                encoder.Save(s);
            if (expected != null) FileVersionStamp.Verify(path, expected);
            File.Move(tmp, path, overwrite);
        }
        finally { Cleanup(() => File.Delete(tmp), "Image save cleanup: "); }
    }
    public static async Task<BitmapSource> Thumbnail(string path)
    {
        if (!IsVideo(path))
            return await Task.Run(() => LoadImage(path, 600));
        if (Ffmpeg == null)
            return VideoPlaceholder();
        var psi = new ProcessStartInfo(Ffmpeg) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in new[] { "-v", "error", "-protocol_whitelist", "file,pipe", "-i", path, "-frames:v", "1", "-vf", "scale=600:-1", "-f", "image2pipe", "-vcodec", "png", "pipe:1" })
            psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var stderr = p.StandardError.ReadToEndAsync();
        using var mem = new MemoryStream();
        var output = p.StandardOutput.BaseStream.CopyToAsync(mem);
        using var limit = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(20));
        try
        {
            await p.WaitForExitAsync(limit.Token);
            await output;
            await stderr;
            if (p.ExitCode != 0 || mem.Length == 0)
                return VideoPlaceholder();
            mem.Position = 0;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = mem;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch { try { p.Kill(true); } catch { } return VideoPlaceholder(); }
    }
    public static BitmapSource VideoPlaceholder()
    {
        var dv = new DrawingVisual();
        using (var c = dv.RenderOpen())
        {
            c.DrawRectangle(new SolidColorBrush(Color.FromRgb(37, 42, 52)), null, new Rect(0, 0, 480, 270));
        }
        var b = new RenderTargetBitmap(480, 270, 96, 96, PixelFormats.Pbgra32);
        b.Render(dv);
        b.Freeze();
        return b;
    }
    public static async Task Trim(string path, double start, double end, System.Threading.CancellationToken cancel = default, string? outputPath = null)
    {
        cancel.ThrowIfCancellationRequested();
        if (Ffmpeg == null)
            throw new InvalidOperationException("未找到 ffmpeg.exe。请将其放入程序 tools 文件夹。");
        var target = outputPath ?? path;
        var stamp = FileVersionStamp.Capture(path);
        var temp = Path.Combine(Path.GetDirectoryName(target)!, ".trimming-" + Guid.NewGuid() + Path.GetExtension(target));
        var psi = new ProcessStartInfo(Ffmpeg) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
        foreach (var a in new[] { "-v", "error", "-nostdin", "-y", "-protocol_whitelist", "file,pipe", "-ss", start.ToString("F3", System.Globalization.CultureInfo.InvariantCulture), "-i", path, "-t", (end - start).ToString("F3", System.Globalization.CultureInfo.InvariantCulture), "-map", "0:v:0", "-map", "0:a?", "-c:v", "libx264", "-preset", "fast", "-crf", "18", "-c:a", "aac", "-movflags", "+faststart", temp })
            psi.ArgumentList.Add(a);
        try
        {
            using var p = Process.Start(psi)!;
            var error = p.StandardError.ReadToEndAsync();
            try { await p.WaitForExitAsync(cancel); }
            catch { try { if (!p.HasExited) p.Kill(true); } catch { } await p.WaitForExitAsync(); await error; throw; }
            if (p.ExitCode != 0 || !File.Exists(temp) || new FileInfo(temp).Length == 0)
                throw new IOException(await error);
            cancel.ThrowIfCancellationRequested();
            if (outputPath == null) FileVersionStamp.Verify(path, stamp);
            File.Move(temp, target, outputPath == null);
        }
        finally { Cleanup(() => File.Delete(temp), "Video export cleanup: "); }
    }
}

