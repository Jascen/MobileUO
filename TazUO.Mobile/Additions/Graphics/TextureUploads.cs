// MobileUO: sends changed pixels to the graphics chip once per draw instead of once per change.
//
// TazUO packs its art into 4096x4096 textures and adds pictures one at a time, hundreds in the frame that enters
// a town. Unity can only upload a whole texture, 64 MB here, and keeps a copy of each version until it is drawn,
// so uploading after every change runs out of memory. New pictures go into small staging textures instead, and the
// graphics chip copies them into place.

using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UGraphics = UnityEngine.Graphics;
using UTexture2D = UnityEngine.Texture2D;

namespace Microsoft.Xna.Framework.Graphics
{
    /// <summary>Main thread only.</summary>
    internal static class TextureUploads
    {
        private const int PageSize = 512, FramesInUse = 4, IdleFrames = 300;

        /// <summary>Larger textures take changes through staging, and keep no copy in ordinary memory.</summary>
        private const int LargestDirect = 256 * 256;

        private sealed class Page
        {
            public UTexture2D Texture;
            public int X, Y, RowHeight, UsedAt;
        }

        private readonly struct Copy
        {
            public Copy(Page page, int x, int y, Texture2D target, Rectangle area)
            {
                Page = page;
                X = x;
                Y = y;
                Target = target;
                Area = area;
            }

            public readonly Page Page;
            public readonly int X, Y;
            public readonly Texture2D Target;
            public readonly Rectangle Area;
        }

        private static readonly bool CanCopy = (SystemInfo.copyTextureSupport & CopyTextureSupport.Basic) != 0;
        private static readonly List<Copy> Copies = new List<Copy>();
        private static readonly List<Page> Filling = new List<Page>();
        private static readonly Queue<Page> Resting = new Queue<Page>();
        private static readonly HashSet<Texture2D> Changed = new HashSet<Texture2D>();

        public static bool IsStaged(int width, int height) => CanCopy && width * height > LargestDirect;

        /// <summary>For small textures, whose own pixels have been written to.</summary>
        public static void MarkChanged(Texture2D texture) => Changed.Add(texture);

        /// <summary>For large ones: holds the pixels until the next draw.</summary>
        public static void Stage(Texture2D target, Rectangle area, ReadOnlySpan<byte> source)
        {
            for (int top = 0; top < area.Height; top += PageSize)
            {
                for (int left = 0; left < area.Width; left += PageSize)
                {
                    int width = Math.Min(PageSize, area.Width - left), height = Math.Min(PageSize, area.Height - top);
                    Page page = Reserve(width, height, out int x, out int y);
                    Span<byte> pixels = page.Texture.GetRawTextureData<byte>().AsSpan();

                    for (int row = 0; row < height; row++)
                    {
                        source.Slice(((top + row) * area.Width + left) * 4, width * 4)
                            .CopyTo(pixels.Slice(((y + row) * PageSize + x) * 4, width * 4));
                    }

                    Copies.Add(new Copy(page, x, y, target, new Rectangle(area.X + left, area.Y + top, width, height)));
                }
            }
        }

        /// <summary>Call before anything is drawn or read back.</summary>
        public static void Flush()
        {
            if (Changed.Count > 0)
            {
                foreach (Texture2D texture in Changed)
                {
                    if (texture.UnityTexture is UTexture2D changed)
                        changed.Apply(false);
                }

                Changed.Clear();
            }

            if (Copies.Count == 0)
                return;

            foreach (Page page in Filling)
                page.Texture.Apply(false);

            // In order, so that the last change to a place wins
            foreach (Copy copy in Copies)
            {
                if (copy.Target.UnityTexture != null)
                    UGraphics.CopyTexture(copy.Page.Texture, 0, 0, copy.X, copy.Y, copy.Area.Width, copy.Area.Height,
                        copy.Target.UnityTexture, 0, 0, copy.Area.X, copy.Area.Y);
            }

            Copies.Clear();

            // The graphics chip may still be reading these for a few frames
            foreach (Page page in Filling)
            {
                page.UsedAt = UnityEngine.Time.frameCount;
                Resting.Enqueue(page);
            }

            Filling.Clear();
        }

        // Fills each page in rows, left to right
        private static Page Reserve(int width, int height, out int x, out int y)
        {
            foreach (Page candidate in Filling)
            {
                if (TryPlace(candidate, width, height, out x, out y))
                    return candidate;
            }

            Page page = NextPage();
            Filling.Add(page);
            TryPlace(page, width, height, out x, out y);
            return page;
        }

        private static bool TryPlace(Page page, int width, int height, out int x, out int y)
        {
            int left = page.X, top = page.Y, rowHeight = page.RowHeight;

            if (left + width > PageSize)
            {
                left = 0;
                top += rowHeight;
                rowHeight = 0;
            }

            x = left;
            y = top;

            if (top + height > PageSize)
                return false;

            page.X = left + width;
            page.Y = top;
            page.RowHeight = Math.Max(rowHeight, height);
            return true;
        }

        private static Page NextPage()
        {
            int frame = UnityEngine.Time.frameCount;
            Page page = null;

            if (Resting.Count > 0 && frame - Resting.Peek().UsedAt >= FramesInUse)
                page = Resting.Dequeue();

            // Entering a town needs many at once; drop those that have gone unused since
            while (Resting.Count > 1 && frame - Resting.Peek().UsedAt > IdleFrames)
                UnityEngine.Object.Destroy(Resting.Dequeue().Texture);

            if (page == null)
            {
                page = new Page
                {
                    Texture = new UTexture2D(PageSize, PageSize, TextureFormat.RGBA32, false, false)
                    {
                        name = "TazUO staging",
                        hideFlags = HideFlags.HideAndDontSave
                    }
                };
            }

            page.X = page.Y = page.RowHeight = 0;
            return page;
        }
    }
}
