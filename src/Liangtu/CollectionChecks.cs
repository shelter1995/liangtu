namespace Liangtu;

public static class CollectionChecks
{
    [STAThread]
    public static int Main(string[] args)
    {
        Settings.Root = Path.GetFullPath(args[0]); Directory.CreateDirectory(Settings.Inbox);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        int failures = 0; var log = new List<string>();
        app.Startup += async (_, _) => {
            async Task Check(string name, Func<Task<bool>> run) {
                try { if (!await run()) throw new Exception("Assertion failed"); log.Add("PASS " + name); }
                catch (Exception e) { failures++; log.Add("FAIL " + name + ": " + e.Message); }
            }
            string Image(string name, string? folder = null) {
                var path = Path.Combine(folder ?? Settings.Inbox, name + ".png");
                MediaTools.SavePng(BitmapSource.Create(24, 18, 96, 96, PixelFormats.Bgra32, null, Enumerable.Repeat((byte)180, 24 * 18 * 4).ToArray(), 96), path); return path;
            }
            async Task<bool> CheckBatch(string operation) {
                var settings = new Settings { AutoHang = true, CollectionRevision = 1, Keep = 0 };
                var recycled = new List<string>();
                var store = new Store(settings, new ClipboardWriter(), recycled.Add);
                for (int i = 0; i < 4; i++) await store.Add(Image($"range-{operation}-{i}"));
                var photos = store.Items.ToArray();
                if (operation == "mount") {
                    store.TakeDownRange(photos);
                    store.Capacity = 2; // Two evictions must join the same commit.
                }
                int changes = 0, cues = 0, writes = store.PersistCount;
                bool aggregate = false;
                store.Changed += p => { changes++; aggregate = p == null; };
                store.Removing += (_, quiet) => { if (!quiet) cues++; };
                store.Added += _ => cues++;
                store.Trashed += _ => cues++;
                switch (operation) {
                    case "mount":
                        foreach (var p in photos) p.NeedsThumbnail = true;
                        await store.MountRange(photos);
                        if (!store.Items.SequenceEqual(photos.Skip(2)) || cues != 1 || store.Items.Any(p => p.NeedsThumbnail)) return false;
                        break;
                    case "take-down":
                        store.TakeDownRange(store.Items);
                        if (store.Items.Count != 0 || store.Collection.Count != 4 || cues != 1) return false;
                        break;
                    case "trash":
                        using (var batch = new Store.Batch(store))
                            foreach (var p in photos) if (!batch.Trash(p)) return false;
                        if (store.Collection.Count != 0 || store.Items.Count != 0 || recycled.Count != 4 || cues != 0) return false;
                        break;
                }
                var saved = Settings.Load();
                return changes == 1 && aggregate && store.PersistCount == writes + 1 &&
                    saved.Items.SequenceEqual(store.Items.Select(p => p.Path)) &&
                    saved.Collection.SequenceEqual(store.Collection.Select(p => p.Path));
            }
            foreach (var operation in new[] { "take-down", "mount", "trash" })
                await Check($"batch {operation} persists once and emits one aggregate change", () => CheckBatch(operation));
            await Check("long screenshots decode by height and enter the collection without enlargement", async () => {
                var path = Path.Combine(Settings.Inbox, "long.png");
                MediaTools.SavePng(BitmapSource.Create(60, 15000, 96, 96, PixelFormats.Bgra32, null, new byte[60 * 15000 * 4], 240), path);
                var thumbnail = await MediaTools.Thumbnail(path);
                var store = new Store(new Settings());
                await store.Add(path);
                return thumbnail.PixelHeight == 600 && thumbnail.PixelWidth is 2 or 3 && thumbnail.IsFrozen &&
                    store.Collection.Single().Image.PixelHeight == 600 && store.Collection.Single().Image.PixelWidth == thumbnail.PixelWidth;
            });
            await Check("thumbnail bounds preserve small images and reject sources over 80 MP", async () => {
                var small = await MediaTools.Thumbnail(Image("small"));
                var path = Path.Combine(Settings.Inbox, "narrow.png");
                MediaTools.SavePng(BitmapSource.Create(1, 4000, 96, 96, PixelFormats.Bgra32, null, new byte[4000 * 4], 4), path);
                var narrow = await MediaTools.Thumbnail(path);
                if (narrow.PixelWidth != 1 || narrow.PixelHeight != 600) return false;
                if (small.PixelWidth != 24 || small.PixelHeight != 18 ||
                    MediaTools.ThumbnailDecodeTarget(1600, 800) != (600, (int?)null) ||
                    MediaTools.ThumbnailDecodeTarget(8000, 10000) != ((int?)null, 600)) return false;
                try { MediaTools.ThumbnailDecodeTarget(8001, 10000); return false; }
                catch (IOException) { return true; }
            });
            await Check("overflow rescan collects missed files once and prunes deleted entries", async () => {
                var folder = Directory.CreateDirectory(Path.Combine(Settings.Root, "rescan-" + Guid.NewGuid())).FullName;
                var settings = new Settings { HandleScreenshots = false, ExtraFolders = new() { folder } };
                var store = new Store(settings);
                var removed = Image("removed", folder);
                await store.Add(removed);
                File.Delete(removed);
                await store.Add(Image("known", folder));
                var known = store.Collection.Last();
                var original = known.Image;
                // Create before subscribing so the normal Created event cannot mask a broken rescan.
                var missed = Image("missed", folder);
                using var watch = new FolderWatch(store, settings);
                watch.TriggerOverflowRescanForTest(folder);
                watch.TriggerOverflowRescanForTest(folder);
                for (var i = 0; i < 100 && !store.Collection.Any(p => p.Path == missed); i++) await Task.Delay(50);
                return store.Collection.Count == 2 && store.Collection.Count(p => p.Path == missed) == 1 &&
                    store.Collection.Contains(known) && known.Image == original && store.Items.All(p => p.Path != removed);
            });
            await Check("bulk take-down preserves inbox originals", async () => {
                var store = new Store(new Settings()); var path = Image("bulk"); await store.Add(path);
                await store.Clear(); return File.Exists(path) && store.Items.Count == 0;
            });
            await Check("capacity overflow preserves inbox originals", async () => {
                var store = new Store(new Settings()) { Capacity = 1 }; var first = Image("overflow-first");
                await store.Add(first); await store.Add(Image("overflow-second")); return File.Exists(first) && store.Items.Count == 1;
            });
            await Check("auto hang disabled collects without appearing; manual remount uses same record", async () => {
                var store = new Store(new Settings { AutoHang = false }); var path = Image("manual"); await store.Add(path);
                if (store.Items.Count != 0 || store.Collection.Count != 1) return false;
                var photo = store.Collection[0]; store.Mount(photo); store.TakeDown(photo); store.Mount(photo); store.Mount(photo);
                return store.Items.Count == 1 && store.Collection.Count == 1 && store.Items[0] == photo && File.Exists(path);
            });
            await Check("migration keeps mounted order and discovers inbox without mounting old files", async () => {
                var one = Image("migration-one"); var two = Image("migration-two"); var orphan = Image("migration-orphan");
                var settings = new Settings { Items = new() { two, one } }; settings.Save();
                var store = new Store(settings); await store.Restore();
                return store.Items.Select(p => p.Path).SequenceEqual(new[] { two, one }) && store.Collection.Any(p => p.Path == orphan)
                    && File.Exists(Path.Combine(Settings.Root, "settings.before-basket.json")) && Settings.Load().CollectionRevision == 1;
            });
            await Check("restart restores basket independently of line", async () => {
                var settings = new Settings { CollectionRevision = 1 }; var store = new Store(settings);
                var one = Image("restart-one"); var two = Image("restart-two"); await store.Add(one); await store.Add(two); store.TakeDown(store.Items[0]);
                var restored = new Store(Settings.Load()); await restored.Restore();
                return restored.Collection.Count == 2 && restored.Items.Count == 1 && restored.Items[0].Path == two;
            });
            await Check("missing file removed from basket and line", async () => {
                var store = new Store(new Settings()); var path = Image("missing"); await store.Add(path); File.Delete(path); store.Prune();
                return store.Items.Count == 0 && store.Collection.Count == 0;
            });
            await Check("offline polling preserves mounted and unmounted photos until reconnection", async () => {
                var presence = FilePresence.Available;
                var store = new Store(new Settings { CollectionRevision = 1 }, new ClipboardWriter(), probeFile: _ => presence);
                await store.Add(Image("offline-mounted")); await store.Add(Image("offline-basket"));
                var mounted = store.Items[0]; var basket = store.Items[1]; store.TakeDown(basket);
                presence = FilePresence.Offline;
                store.Prune(); store.Prune(); store.Mount(basket);
                if (!mounted.Offline || !basket.Offline || store.Items.Single() != mounted || store.Collection.Count != 2) return false;
                presence = FilePresence.Available;
                store.Prune();
                if (store.Collection.Any(p => p.Offline || !p.NeedsThumbnail || p.ThumbnailAttempt == default)) return false;
                await Task.WhenAll(store.EnsureThumbnail(mounted), store.EnsureThumbnail(basket));
                return store.Items.Single() == mounted && store.Collection.SequenceEqual(new[] { mounted, basket })
                    && store.Collection.All(p => !p.NeedsThumbnail);
            });
            await Check("missing sync folder survives restore, polling and restart, then reloads on return", async () => {
                var folder = Path.Combine(Settings.Root, "sync-" + Guid.NewGuid());
                var path = Path.Combine(folder, "offline.png");
                var deleted = Path.Combine(Settings.Inbox, "absent-" + Guid.NewGuid(), "deleted.png");
                var settings = new Settings { CollectionRevision = 1, ExtraFolders = new() { folder },
                    Collection = new() { path, deleted }, Items = new() { deleted, path } };
                var store = new Store(settings); await store.Restore(); store.Prune();
                var photo = store.Collection.Single();
                if (photo.Path != path || !photo.Offline || !photo.NeedsThumbnail || photo.ThumbnailAttempt != default || store.Items.Single() != photo) return false;
                var saved = Settings.Load();
                if (saved.Collection.Single() != path || saved.Items.Single() != path) return false;
                var restored = new Store(saved); await restored.Restore();
                var offline = restored.Items.Single();
                await restored.EnsureThumbnail(offline);
                if (!offline.Offline || restored.Collection.Single() != offline || offline.ThumbnailAttempt != default) return false;
                Directory.CreateDirectory(folder); Image("offline", folder);
                restored.Prune();
                if (offline.Offline || offline.ThumbnailAttempt == default) return false;
                await restored.EnsureThumbnail(offline);
                return !offline.NeedsThumbnail && restored.Items.Single() == offline && restored.Collection.Single() == offline;
            });
            await Check("deleted file in an accessible external folder is pruned and stays removed", async () => {
                var folder = Directory.CreateDirectory(Path.Combine(Settings.Root, "local")).FullName;
                var path = Image("local-delete", folder);
                var store = new Store(new Settings { CollectionRevision = 1, ExtraFolders = new() { folder } });
                await store.Add(path);
                if (store.Items.Count != 1 || store.Collection.Count != 1) return false;
                File.Delete(path); store.Prune();
                var saved = Settings.Load();
                return Directory.Exists(folder) && store.Items.Count == 0 && store.Collection.Count == 0
                    && saved.CollectionRevision == 1 && saved.Items.Count == 0 && saved.Collection.Count == 0;
            });
            await Check("explicit deletion moves collected file to recycle bin", async () => {
                var store = new Store(new Settings { AutoHang = false }); var path = Image("explicit-trash"); await store.Add(path);
                return store.Trash(store.Collection[0]) && !File.Exists(path) && store.Collection.Count == 0;
            });
            await Check("failed deletion preserves collection and reports error", async () => {
                var store = new Store(new Settings()); var path = Image("locked-trash"); await store.Add(path); var errors = 0; store.Error += _ => errors++;
                using var held = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None);
                return !store.Trash(store.Collection[0]) && store.Collection.Count == 1 && store.Items.Count == 1 && errors == 1;
            });
            await Check("restore keeps temporarily unreadable collection records", async () => {
                var path = Image("locked-restore"); var settings = new Settings { CollectionRevision = 1, Collection = new() { path } }; settings.Save();
                using var held = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None);
                var restored = new Store(Settings.Load()); await restored.Restore();
                return restored.Collection.Any(p => p.Path == path) && Settings.Load().Collection.Contains(path);
            });
            await Check("restore publishes once without transiently hanging history", async () => {
                var paths = Enumerable.Range(0, 20).Select(i => Image("history-" + i)).ToList();
                var store = new Store(new Settings { CollectionRevision = 1, Collection = paths, Items = new() { paths[0] } });
                int notifications = 0, maximumMounted = 0; store.Changed += _ => { notifications++; maximumMounted = Math.Max(maximumMounted, store.Items.Count); };
                await store.Restore(); return notifications == 1 && maximumMounted == 1 && store.Collection.Count == 20;
            });
            await Check("bulk take-down does not remove a newer explicit remount", async () => {
                var store = new Store(new Settings { Keep = 100 }); foreach(var i in Enumerable.Range(0, 4)) await store.Add(Image("batch-" + i));
                var last = store.Items.Last(); var clear = store.Clear(); store.TakeDown(last); store.Mount(last); await clear;
                return store.Items.Contains(last) && File.Exists(last.Path);
            });
            await File.WriteAllLinesAsync(Path.Combine(Settings.Root, "results.txt"), log);
            app.Shutdown(failures == 0 ? 0 : 1);
        };
        return app.Run();
    }
}
