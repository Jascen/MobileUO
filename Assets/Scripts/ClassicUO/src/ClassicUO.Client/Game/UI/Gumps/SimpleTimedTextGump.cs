// MobileUO: ported from TazUO, using Label instead of TazUO's TextBox
using ClassicUO.Assets;
using ClassicUO.Game.UI.Controls;
using System;

namespace ClassicUO.Game.UI.Gumps
{
    internal class SimpleTimedTextGump : Gump
    {
        private readonly DateTime expireAt;

        public SimpleTimedTextGump(World world, string text, ushort hue, TimeSpan duration, int width) : base(world, 0, 0)
        {
            // Don't show the mobile close button on a floating label
            CanCloseWithRightClick = false;
            CanCloseWithEsc = false;

            expireAt = DateTime.UtcNow.Add(duration);

            Label label = new Label(text, true, hue, width, style: FontStyle.BlackBorder, align: TEXT_ALIGN_TYPE.TS_CENTER);
            Add(label);
            Width = label.Width;
            Height = label.Height;
        }

        public override void Update()
        {
            base.Update();

            if (DateTime.UtcNow >= expireAt)
                Dispose();
        }
    }
}
