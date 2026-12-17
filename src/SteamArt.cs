using System.Windows.Media.Imaging;
using Microsoft.Win32;

internal static class SteamArt
{
    // Steam may use a flat library cache or one content hash directory per asset.
    public static Dictionary<string, BitmapSource> Load(string library = null)
    {
        var result = new Dictionary<string, BitmapSource>();
        if (library == null)
        {
            try
            {
                var steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", "") as string;
                if (string.IsNullOrEmpty(steam) || !Path.IsPathFullyQualified(steam)) return result;
                library = Path.Combine(steam, "appcache", "librarycache");
            }
            catch { return result; }
        }
        for (int i = 0; i < Games.Length; i++)
        {
            var app = Games[i].Steam.ToString();
            var folder = Path.Combine(library, app);
            var paths = new List<string> { folder };
            try
            {
                paths.AddRange(Directory.EnumerateDirectories(folder)
                    .Where(x => Regex.IsMatch(Path.GetFileName(x), "^[0-9a-fA-F]{40}$"))
                    .Take(64).Where(x => !File.GetAttributes(x).HasFlag(FileAttributes.ReparsePoint)));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            foreach (bool thumb in new[] { false, true })
            {
                // Store headers for Metro advertise Next Gen. Only the Legacy build is supported.
                var names = thumb && i != 0 ? new[] { "library_header", "header", "library_capsule", "library_600x900", "library_hero" } : new[] { "library_hero" };
                var key = i + (thumb ? "t" : "");
                foreach (var name in names)
                {
                    var files = paths.Select(x => Path.Combine(x, name + ".jpg")).Append(Path.Combine(library, app + "_" + name + ".jpg"));
                    foreach (var file in files.Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc))
                    {
                        try
                        {
                            using var input = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                            if (input.Length is < 100 or > 16777216) continue;
                            var frame = BitmapFrame.Create(input, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                            if (frame.PixelWidth is < 100 or > 8192 || frame.PixelHeight is < 48 or > 4096) continue;
                            input.Position = 0;
                            var image = new BitmapImage();
                            image.BeginInit();
                            image.CacheOption = BitmapCacheOption.OnLoad;
                            image.StreamSource = input;
                            image.DecodePixelWidth = Math.Min(frame.PixelWidth, thumb ? 300 : 1920);
                            image.EndInit();
                            image.Freeze();
                            result[key] = image;
                            break;
                        }
                        catch (Exception e) when (e is not OutOfMemoryException) { /* Steam may be replacing this image. */ }
                    }
                    if (result.ContainsKey(key)) break;
                }
            }
        }
        return result;
    }
}

