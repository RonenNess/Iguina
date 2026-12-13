using Iguina.Defs;
using Iguina.Drivers;
using Iguina.Entities;

namespace Iguina.Tests
{
    /// <summary>
    /// Tests for the slider filled track source rect.
    /// </summary>
    public class SliderFilledTrackTests
    {
        static readonly Rectangle TrackSrc = new Rectangle(0, 0, 80, 8);
        static readonly Rectangle FilledSrc = new Rectangle(0, 100, 80, 8);

        /// <summary>
        /// Renderer that records textures drawn, and the scissor region they were drawn with.
        /// </summary>
        class RecordingRenderer : TestRenderer, IRenderer
        {
            public List<(Rectangle Dest, Rectangle Source, Rectangle? Scissor)> Textures = new();

            public new void DrawTexture(string? effectIdentifier, string textureId, Rectangle destRect, Rectangle sourceRect, Color color)
            {
                Textures.Add((destRect, sourceRect, GetScissorRegion()));
            }
        }

        static (RecordingRenderer, Slider) CreateSlider(bool framed, bool setFilledRect, Orientation orientation = Orientation.Horizontal)
        {
            var renderer = new RecordingRenderer();
            var system = new UISystem(renderer, new ScriptedInputProvider());
            var state = new StyleSheetState();
            if (framed)
            {
                state.FillTextureFramed = new FramedTexture()
                {
                    TextureId = "tex",
                    ExternalSourceRect = TrackSrc,
                    InternalSourceRect = new Rectangle(4, 0, 72, 8)
                };
            }
            else
            {
                state.FillTextureStretched = new StretchedTexture() { TextureId = "tex", SourceRect = TrackSrc };
            }
            if (setFilledRect) { state.FilledTrackSourceRect = FilledSrc; }
            var sliderStyle = new StyleSheet() { Default = state };
            var handleStyle = new StyleSheet() { Default = new StyleSheetState() };

            var slider = system.Root.AddChild(new Slider(system, sliderStyle, handleStyle, orientation));
            slider.Anchor = Anchor.TopLeft;
            if (orientation == Orientation.Horizontal) { slider.Size.SetPixels(200, 8); }
            else { slider.Size.SetPixels(8, 200); }
            slider.Handle.Size.SetPixels(10, 10);
            slider.MinValue = 0;
            slider.MaxValue = 10;
            slider.Value = 5;

            // update and draw a few times so handle position is set
            for (int i = 0; i < 3; ++i)
            {
                system.Update(0.01f);
                system.Draw();
            }
            renderer.Textures.Clear();
            system.Update(0.01f);
            system.Draw();
            return (renderer, slider);
        }

        [Test]
        public void TestNoFilledTrackByDefault()
        {
            var (renderer, _) = CreateSlider(false, false);
            Assert.That(renderer.Textures.Count, Is.EqualTo(1));
            Assert.That(renderer.Textures[0].Source, Is.EqualTo(TrackSrc));
        }

        [Test]
        public void TestStretchedFilledTrack()
        {
            var (renderer, slider) = CreateSlider(false, true);
            var filled = renderer.Textures.Where(x => x.Source.Equals(FilledSrc)).ToList();
            Assert.That(filled.Count, Is.EqualTo(1));

            // drawn over the entire slider, but clipped to the part left of the handle center
            Assert.That(filled[0].Dest, Is.EqualTo(slider.LastBoundingRect));
            var scissor = filled[0].Scissor!.Value;
            var handleCenter = slider.Handle.LastBoundingRect.X + slider.Handle.LastBoundingRect.Width / 2;
            Assert.That(scissor.X, Is.EqualTo(slider.LastBoundingRect.X));
            Assert.That(scissor.Right, Is.EqualTo(handleCenter));

            // scissor is restored after drawing
            Assert.That(renderer.GetScissorRegion(), Is.Null);
        }

        [Test]
        public void TestFramedFilledTrackKeepsFrame()
        {
            var (renderer, _) = CreateSlider(true, true);
            var filledSources = renderer.Textures.Where(x => x.Scissor.HasValue).Select(x => x.Source).ToList();
            Assert.That(filledSources, Is.Not.Empty);
            Assert.That(filledSources.All(x => x.Y == FilledSrc.Y), Is.True);
            Assert.That(filledSources, Does.Contain(new Rectangle(0, 100, 4, 8)));   // left frame
            Assert.That(filledSources, Does.Contain(new Rectangle(76, 100, 4, 8)));  // right frame
        }

        [Test]
        public void TestFilledTrackFollowsValue()
        {
            var (renderer, slider) = CreateSlider(false, true);
            var halfWidth = renderer.Textures.First(x => x.Source.Equals(FilledSrc)).Scissor!.Value.Width;

            slider.Value = 0;
            slider.UISystem.Update(0.01f);
            renderer.Textures.Clear();
            slider.UISystem.Update(0.01f);
            slider.UISystem.Draw();
            var minWidth = renderer.Textures.FirstOrDefault(x => x.Source.Equals(FilledSrc)).Scissor?.Width ?? 0;

            slider.Value = 10;
            slider.UISystem.Update(0.01f);
            renderer.Textures.Clear();
            slider.UISystem.Update(0.01f);
            slider.UISystem.Draw();
            var maxWidth = renderer.Textures.First(x => x.Source.Equals(FilledSrc)).Scissor!.Value.Width;

            Assert.That(minWidth, Is.LessThan(halfWidth));
            Assert.That(maxWidth, Is.GreaterThan(halfWidth));
        }

        [Test]
        public void TestVerticalFilledTrackFromBottom()
        {
            var (renderer, slider) = CreateSlider(false, true, Orientation.Vertical);
            var scissor = renderer.Textures.First(x => x.Source.Equals(FilledSrc)).Scissor!.Value;
            Assert.That(scissor.Bottom, Is.EqualTo(slider.LastBoundingRect.Bottom));
            Assert.That(scissor.Y, Is.GreaterThan(slider.LastBoundingRect.Y));
        }
    }
}
