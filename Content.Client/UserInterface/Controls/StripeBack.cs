// SPDX-License-Identifier: MIT

using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.UserInterface.Controls
{
    public sealed class StripeBack : Container
    {
        private const float PadSize = 4;
        private const float EdgeSize = 2;
        private static readonly Color EdgeColor = Color.FromHex("#525252ff");

        private bool _hasTopEdge = true;
        private bool _hasBottomEdge = true;
        private bool _hasMargins = true;

        public const string StylePropertyBackground = "background";

        public bool HasTopEdge
        {
            get => _hasTopEdge;
            set
            {
                _hasTopEdge = value;
                InvalidateMeasure();
            }
        }

        public bool HasBottomEdge
        {
            get => _hasBottomEdge;
            set
            {
                _hasBottomEdge = value;
                InvalidateMeasure();
            }
        }

        public bool HasMargins
        {
            get => _hasMargins;
            set
            {
                _hasMargins = value;
                InvalidateMeasure();
            }
        }

        protected override Vector2 MeasureOverride(Vector2 availableSize)
        {
            var padSize = HasMargins ? PadSize : 0;
            var padSizeTotal = 0f;

            if (HasBottomEdge)
                padSizeTotal += padSize + EdgeSize;
            if (HasTopEdge)
                padSizeTotal += padSize + EdgeSize;

            var size = Vector2.Zero;

            availableSize.Y -= padSizeTotal;

            foreach (var child in Children)
            {
                child.Measure(availableSize);
                size = Vector2.Max(size, child.DesiredSize);
            }

            return size + new Vector2(0, padSizeTotal);
        }

        protected override Vector2 ArrangeOverride(Vector2 finalSize)
        {
            var padSize = HasMargins ? PadSize : 0;

            // GraveShift - build the box in one step and clamp its height at zero. When this control is given
            // less height than its edge insets, the upstream code built a box with Top > Bottom, which is a debug
            // assert in UIBox2 (client crash). Release builds already clamp the same way, and nothing changes for
            // any height that fits the insets.
            var top = HasTopEdge ? padSize + EdgeSize : 0;
            var bottom = HasBottomEdge ? padSize + EdgeSize : 0;
            var box = new UIBox2(0, top, finalSize.X, MathF.Max(top, finalSize.Y - bottom));
            // GraveShift end

            foreach (var child in Children)
            {
                child.Arrange(box);
            }

            return finalSize;
        }


        protected override void Draw(DrawingHandleScreen handle)
        {
            var padSize = HasMargins ? PadSize : 0;

            // GraveShift - build the boxes in one step and clamp them, as in ArrangeOverride. The upstream code built
            // boxes with Top > Bottom (debug assert in UIBox2, client crash) when the control is shorter than its
            // edge insets. That also happens to a control that exactly fits them, because pixel sizes are rounded
            // down at fractional UI scales. This draws exactly what release builds drew, where UIBox2 clamps.
            var topInset = HasTopEdge ? (padSize + EdgeSize) * UIScale : 0;
            var bottomInset = HasBottomEdge ? (padSize + EdgeSize) * UIScale : 0;
            var centerBottom = MathF.Max(topInset, PixelHeight - bottomInset);

            if (HasTopEdge)
            {
                handle.DrawRect(new UIBox2(0, padSize * UIScale, PixelWidth, topInset), EdgeColor);
            }

            if (HasBottomEdge)
            {
                handle.DrawRect(
                    new UIBox2(0, centerBottom, PixelWidth, MathF.Max(centerBottom, PixelHeight - padSize * UIScale)),
                    EdgeColor);
            }

            GetActualStyleBox()?.Draw(handle, new UIBox2(0, topInset, PixelWidth, centerBottom), UIScale);
            // GraveShift end
        }

        private StyleBox? GetActualStyleBox()
        {
            return TryGetStyleProperty(StylePropertyBackground, out StyleBox? box) ? box : null;
        }
    }
}
