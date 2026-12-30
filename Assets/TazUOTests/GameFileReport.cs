using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using ClassicUO.Assets;
using ClassicUO.Utility;

namespace MobileUO.TazUOTests
{
    /// <summary>
    /// Reads a UO folder through the loaders and writes one line per item: category, id, hash.
    /// Two builds that read the same files correctly produce the same lines.
    /// Define DEV_REFERENCE to compile this against MobileUO dev's loaders instead of TazUO's.
    /// </summary>
    public static class GameFileReport
    {
        private const int AnimationBodies = 2048;

        private static ulong _hash;

        public static List<string> Create(string uoPath, ClientVersion version, StreamWriter output)
        {
            var summary = new List<string>();
#if !DEV_REFERENCE
            summary.Add(CheckMemoryLayouts());
#endif
            var total = Stopwatch.StartNew();
            var files = new UOFileManager(version, uoPath);

            try
            {
#if DEV_REFERENCE
                files.Load(false, "ENU");
#else
                files.Load(false, "ENU", null);
#endif
                summary.Add($"load {total.ElapsedMilliseconds} ms{MemoryUse.Describe()}");

                Section(summary, output, "land", files.TileData.LandData.Length, i =>
                {
                    ref LandTiles t = ref files.TileData.LandData[i];
                    Add((ulong)t.Flags); Add(t.TexID); Add(t.Name);
                    return true;
                });
                Section(summary, output, "static", files.TileData.StaticData.Length, i =>
                {
                    ref StaticTiles t = ref files.TileData.StaticData[i];
                    Add((ulong)t.Flags); Add(t.Weight); Add(t.Layer); Add((ulong)t.Count); Add(t.AnimID);
                    Add(t.Hue); Add(t.LightIndex); Add(t.Height); Add(t.Name);
                    return true;
                });
                Section(summary, output, "hue", files.Hues.HuesRange.Length * 8, i =>
                {
                    for (int c = 0; c < 32; c++)
                        Add(files.Hues.HuesRange[i / 8].Entries[i % 8].ColorTable[c]);
                    return true;
                });
                Section(summary, output, "cliloc", 3020000, i => i >= 500000 && AddText(files.Clilocs.GetString(i)));
                Section(summary, output, "art", files.Arts.File.Entries.Length, i =>
                {
                    ArtInfo a = files.Arts.GetArt((uint)i);
                    return AddImage(a.Pixels, a.Width, a.Height);
                });
                Section(summary, output, "gump", files.Gumps.File.Entries.Length, i =>
                {
                    GumpInfo g = files.Gumps.GetGump((uint)i);
                    return AddImage(g.Pixels, g.Width, g.Height);
                });
                Section(summary, output, "texmap", files.Texmaps.File.Entries.Length, i =>
                {
                    TexmapInfo t = files.Texmaps.GetTexmap((uint)i);
                    return AddImage(t.Pixels, t.Width, t.Height);
                });
                Section(summary, output, "light", files.Lights.File.Entries.Length, i =>
                {
                    LightInfo l = files.Lights.GetLight((uint)i);
                    return AddImage(l.Pixels, l.Width, l.Height);
                });
                Section(summary, output, "multi", files.Multis.File.Entries.Length, i =>
                {
                    List<MultiInfo> parts = files.Multis.GetMultis((uint)i);
                    if (parts == null || parts.Count == 0)
                        return false;
                    foreach (MultiInfo p in parts)
                    {
                        Add(p.ID); Add((ulong)p.X); Add((ulong)p.Y); Add((ulong)p.Z); Add(p.IsVisible ? 1ul : 0ul);
                    }
                    return true;
                });
                Section(summary, output, "sound", 4096, i =>
                {
                    if (!files.Sounds.TryGetSound(i, out byte[] data, out string name) || data == null)
                        return false;
                    Add(name);
                    foreach (byte b in data)
                        Add(b);
                    return true;
                });

                foreach (int map in new[] { 0, 2, 4 })
                {
                    files.Maps.LoadMap(map);
                    int blocksHigh = files.Maps.MapBlocksSize[map, 1];
                    Section(summary, output, "map" + map, files.Maps.MapBlocksSize[map, 0], x =>
                    {
                        for (int y = 0; y < blocksHigh; y++)
                            AddMapBlock(files, map, x, y);
                        return true;
                    });
                }

                Section(summary, output, "animation", AnimationBodies * 5, i => AddAnimation(files, version, (ushort)(i / 5), i % 5));
            }
            finally
            {
                files.Dispose();
            }

            summary.Add($"total {total.ElapsedMilliseconds} ms{MemoryUse.Describe()}");
            return summary;
        }

#if !DEV_REFERENCE
        /// <summary>The overlay and stand-ins rely on these layouts, so check them on every runtime.</summary>
        private static unsafe string CheckMemoryLayouts()
        {
            var numbers = new List<int> { 3, 1, 4, 1, 5 };
            Span<int> span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(numbers);
            span[2] = 40;

            bool ok = sizeof(HuesBlock) == 88
                && sizeof(HuesGroup) == 708
                && sizeof(MapBlock) == 196
                && span.Length == 5 && numbers[2] == 40 && span[4] == 5;

            return ok ? "memory layouts ok" : throw new InvalidOperationException("Unexpected memory layout");
        }
#endif

        private static void AddMapBlock(UOFileManager files, int map, int x, int y)
        {
            ref IndexMap index = ref files.Maps.GetIndex(map, x, y);

            if (!index.IsValid() || index.MapFile == null)
                return;

#if DEV_REFERENCE
            MapBlock block = index.MapFile.ReadMapBlockAt((long)index.MapAddress);
#else
            MapBlock block = index.MapFile.ReadAt<MapBlock>((long)index.MapAddress);
#endif

            for (int c = 0; c < 64; c++)
            {
                MapCells cell = block.Cells[c];
                Add(cell.TileID);
                Add((ulong)cell.Z);
            }

            Add(index.StaticCount);
        }

        private static bool AddAnimation(UOFileManager files, ClientVersion version, ushort body, int direction)
        {
            ushort hue = 0;
            var flags = AnimationFlags.None;
            ReadOnlySpan<AnimationsLoader.AnimationDirection> indices =
                files.Animations.GetIndices(version, body, ref hue, ref flags, out int fileIndex, out AnimationGroupsType _);

            if (direction >= indices.Length || indices[direction].Size == 0)
                return false;

            Add(hue);
            Add((ulong)flags);

            foreach (ref AnimationsLoader.FrameInfo frame in files.Animations.ReadMULAnimationFrames(fileIndex, indices[direction]))
            {
                Add((ulong)frame.Num); Add((ulong)frame.CenterX); Add((ulong)frame.CenterY);
                Add((ulong)frame.Width); Add((ulong)frame.Height);

                int size = frame.Width * frame.Height;
                for (int p = 0; p < size; p++)
                    Add(frame.Pixels[p]);
            }

            return true;
        }

        private static void Section(List<string> summary, StreamWriter output, string name, int count, Func<int, bool> read)
        {
            var timer = Stopwatch.StartNew();
            ulong all = 14695981039346656037;
            int found = 0, failed = 0;

            for (int i = 0; i < count; i++)
            {
                _hash = 14695981039346656037;
                string value;

                try
                {
                    if (!read(i))
                        continue;
                    value = _hash.ToString("x16", CultureInfo.InvariantCulture);
                    found++;
                }
                catch (Exception e)
                {
                    value = "error " + e.GetType().Name;
                    if (failed++ == 0)
                        UnityEngine.Debug.LogWarning($"[TazUO test] {name} {i}: {e}");
                }

                output.Write(name); output.Write(' '); output.Write(i); output.Write(' '); output.WriteLine(value);
                all = (all ^ _hash) * 1099511628211;
            }

            summary.Add($"{name} items={found} errors={failed} hash={all:x16} {timer.ElapsedMilliseconds} ms");
        }

        private static void Add(ulong value) => _hash = (_hash ^ value) * 1099511628211;

        private static void Add(string text)
        {
            if (text == null)
            {
                Add(ulong.MaxValue);
                return;
            }

            foreach (char c in text)
                Add(c);
        }

        private static bool AddText(string text)
        {
            if (string.IsNullOrEmpty(text))
                return false;

            Add(text);
            return true;
        }

        private static bool AddImage(Span<uint> pixels, int width, int height)
        {
            if (pixels.IsEmpty)
                return false;

            Add((ulong)width);
            Add((ulong)height);

            foreach (uint pixel in pixels)
                Add(pixel);

            return true;
        }
    }
}
