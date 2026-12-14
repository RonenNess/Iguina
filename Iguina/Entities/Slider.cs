using Iguina.Defs;
using Iguina.Utils;

namespace Iguina.Entities
{
    /// <summary>
    /// A slider to get numeric input.
    /// </summary>
    public class Slider : Entity
    {
        /// <summary>
        /// The entity used as the slider handle.
        /// </summary>
        public Entity Handle { get; private set; }

        /// <summary>
        /// Slider orientation.
        /// </summary>
        public Orientation Orientation { get; private set; }

        /// <summary>
        /// How much to change value via mouse wheel scroll.
        /// </summary>
        public int MouseWheelStep = 1;

        /// <summary>
        /// How much to change value via keyboard interactions.
        /// </summary>
        public int KeyboardStep = 1;

        // current handle offset
        float _currHandleOffset;

        /// <inheritdoc/>
        internal override bool LockFocusWhileMouseDown => true;

        /// <inheritdoc/>
        internal override bool CanGetFocusWhileMouseIsDown => false;

        /// <inheritdoc/>
        internal override bool Interactable => true;

        /// <summary>
        /// Slider min value.
        /// </summary>
        public virtual int MinValue
        {
            get => _minValue;
            set
            {
                if (_minValue != value)
                {
                    _minValue = value;
                    if (_maxValue < _minValue) { throw new ArgumentOutOfRangeException(nameof(value), "Slider min value must be smaller than max value!"); }
                    if (_value < _minValue)
                    {
                        _value = _minValue;
                    }
                }
            }
        }
        int _minValue = 0;

        /// <summary>
        /// Slider max value.
        /// </summary>
        public virtual int MaxValue
        {
            get => _maxValue;
            set
            {
                if (_maxValue != value)
                {
                    _maxValue = value;
                    if (_maxValue < _minValue) { throw new ArgumentOutOfRangeException(nameof(value), "Slider max value must be bigger than min value!"); }
                    if (_value > _maxValue)
                    {
                        _value = _maxValue;
                    }
                }
            }
        } 
        int _maxValue = 10;

        /// <summary>
        /// Set / get current value.
        /// </summary>
        public int Value
        {
            get => _value;
            set
            {
                if (_value != value)
                {
                    if (value < MinValue) { throw new ArgumentOutOfRangeException(nameof(value), "Slider value can't be smaller than min value!"); }
                    if (value > MaxValue) { throw new ArgumentOutOfRangeException(nameof(value), "Slider value can't be bigger than max value!"); }
                    _value = value;
                    Events.OnValueChanged?.Invoke(this);
                    UISystem.Events.OnValueChanged?.Invoke(this);
                }
            }
        }
        int _value = 5;

        /// <summary>
        /// Set current value, after clamping it to be between min and max.
        /// </summary>
        public int ValueSafe
        {
            get => Value;
            set
            {
                Value = Math.Clamp(value, MinValue, MaxValue);
            }
        }

        /// <summary>
        /// Slider steps count (or 0 for MaxValue - MinValue).
        /// </summary>
        public uint StepsCount
        {
            get => _stepsCount;
            set
            {
                if (_stepsCount != value)
                {
                    _stepsCount = value;
                    if (value > ValueRange)
                    {
                        throw new ArgumentOutOfRangeException(nameof(value), "Slider steps count can't be bigger than ValueRange (max - min) value!");
                    }
                    Value = MinValue;
                }
            }
        }
        uint _stepsCount = 0;

        /// <summary>
        /// Get value, as percent between 0.f and 1.f.
        /// </summary>
        public float ValuePercent => (float)(Value - MinValue) / (float)(MaxValue - MinValue);

        /// <summary>
        /// If true, slider direction will be flipped.
        /// </summary>
        public bool FlippedDirection = false;

        // so we can point and drag handle
        /// <inheritdoc/>
        protected override bool WalkInternalChildren => true;

        /// <summary>
        /// Get the value range based on max and min values.
        /// </summary>
        public int ValueRange => MaxValue - MinValue;

        /// <summary>
        /// If true, this slider will set its range (min, max, and steps count) automatically, based on the entity size.
        /// </summary>
        public bool AutoSetRange = false;

        /// <summary>
        /// Create the slider.
        /// </summary>
        /// <param name="system">Parent UI system.</param>
        /// <param name="stylesheet">Slider stylesheet.</param>
        /// <param name="stylesheet">Slider handle stylesheet.</param>
        /// <param name="orientation">Slider orientation.</param>
        public Slider(UISystem system, StyleSheet? stylesheet, StyleSheet? handleStylesheet, Orientation orientation = Orientation.Horizontal) : base(system, stylesheet)
        {
            // set orientation and call default anchor and size again
            Orientation = orientation;
            CalculateDefaultAnchorAndSize();

            // create handle
            Handle = new Entity(system, handleStylesheet);
            Handle.CopyStateFrom = this;
            Handle.Anchor = (orientation == Orientation.Horizontal) ? Anchor.CenterLeft : Anchor.TopCenter;
            Handle.TransferInteractionsTo = this;
            AddChildInternal(Handle);
            Handle.IgnoreScrollOffset = true;
        }

        /// <summary>
        /// Create the slider with default stylesheets.
        /// </summary>
        /// <param name="system">Parent UI system.</param>
        /// <param name="orientation">Slider orientation.</param>
        public Slider(UISystem system, Orientation orientation = Orientation.Horizontal) : 
            this(system, 
                (orientation == Orientation.Horizontal) ? system.DefaultStylesheets.HorizontalSliders : system.DefaultStylesheets.VerticalSliders,
                (orientation == Orientation.Horizontal) ? system.DefaultStylesheets.HorizontalSlidersHandle : system.DefaultStylesheets.VerticalSlidersHandle,
                orientation)
        {
        }

        /// <summary>
        /// If the slider internal region (after padding) is shorter than this fraction of the slider length, the slider is considered too small for its padding.
        /// In this case, the padding is ignored and the handle will move along the slider entire length (and shrink, if needed).
        /// </summary>
        /// <remarks>
        /// This happens, for example, with scrollbars of short panels, when the scrollbar padding is bigger than its height.
        /// </remarks>
        public float MinInternalLengthRatio = 0.25f;

        // handle original length, if we had to shrink it because the slider is too small
        Measurement? _handleOriginalLength;

        /// <inheritdoc/>
        protected override DrawMethodResult Draw(DrawMethodResult parentDrawResult, DrawMethodResult? siblingDrawResult, bool dryRun)
        {
            var ret = base.Draw(parentDrawResult, siblingDrawResult, dryRun);

            // get slider length and internal length (the range the handle moves on)
            bool horizontal = (Orientation == Orientation.Horizontal);
            int length = horizontal ? ret.BoundingRect.Width : ret.BoundingRect.Height;
            int internalLength = horizontal ? ret.InternalBoundingRect.Width : ret.InternalBoundingRect.Height;

            // slider is too small for its padding? use its entire length instead, while keeping handle inside the slider
            if ((length > 0) && (internalLength < length * MinInternalLengthRatio))
            {
                // shrink handle if it takes more than half the slider length
                _handleOriginalLength ??= horizontal ? Handle.Size.X : Handle.Size.Y;
                int handleLength = Math.Min(_handleOriginalLength.Value.GetValueInPixels(length), length / 2);
                if (horizontal) { Handle.Size.X.SetPixels(handleLength); }
                else { Handle.Size.Y.SetPixels(handleLength); }

                // set internal region so that handle center moves between its half-size from both edges
                int start = (horizontal ? ret.BoundingRect.Left : ret.BoundingRect.Top) + handleLength / 2;
                int newInternalLength = Math.Max(1, length - handleLength);
                if (horizontal)
                {
                    ret.InternalBoundingRect.X = start;
                    ret.InternalBoundingRect.Width = newInternalLength;
                }
                else
                {
                    ret.InternalBoundingRect.Y = start;
                    ret.InternalBoundingRect.Height = newInternalLength;
                }
            }
            // restore handle size if we previously shrank it
            else if (_handleOriginalLength.HasValue)
            {
                if (horizontal) { Handle.Size.X = _handleOriginalLength.Value; }
                else { Handle.Size.Y = _handleOriginalLength.Value; }
                _handleOriginalLength = null;
            }

            // draw the filled part of the track
            if (!dryRun)
            {
                DrawFilledTrack(ret.BoundingRect, ret.InternalBoundingRect);
            }

            return ret;
        }

        /// <summary>
        /// Draw the filled part of the track (between the min value side and the handle), if the stylesheet defines 'FilledTrackSourceRect'.
        /// </summary>
        /// <param name="boundingRect">Slider bounding rect.</param>
        /// <param name="internalBoundingRect">Slider internal bounding rect (the region the handle moves on).</param>
        protected virtual void DrawFilledTrack(Rectangle boundingRect, Rectangle internalBoundingRect)
        {
            // no fill textures or no range? skip
            if (!DrawFillTexture || (ValueRange <= 0) || !Handle.Visible) { return; }

            // a slider squeezed to nothing (a scrollbar in a list too short for it) has no track to fill, and its
            // inverted rect would make the clamps below throw
            if ((boundingRect.Width <= 0) || (boundingRect.Height <= 0)) { return; }

            // get handle center position, relative to the internal region start
            bool horizontal = (Orientation == Orientation.Horizontal);
            int handleCenter = (int)_currHandleOffset + (horizontal ? Handle.LastBoundingRect.Width : Handle.LastBoundingRect.Height) / 2;

            // calculate the filled region. min value is on the left for horizontal sliders, and at the bottom for vertical sliders (unless flipped)
            var filledRect = boundingRect;
            if (horizontal)
            {
                int split = Math.Clamp(internalBoundingRect.Left + handleCenter, boundingRect.Left, boundingRect.Right);
                if (FlippedDirection) { filledRect.X = split; filledRect.Width = boundingRect.Right - split; }
                else { filledRect.Width = split - boundingRect.Left; }
            }
            else
            {
                int split = Math.Clamp(internalBoundingRect.Top + handleCenter, boundingRect.Top, boundingRect.Bottom);
                if (FlippedDirection) { filledRect.Height = split - boundingRect.Top; }
                else { filledRect.Y = split; filledRect.Height = boundingRect.Bottom - split; }
            }
            if ((filledRect.Width <= 0) || (filledRect.Height <= 0)) { return; }

            // clip to the filled region, without exceeding the current scissor region
            var prevScissor = UISystem.Renderer.GetScissorRegion();
            var clipRect = prevScissor.HasValue ? Rectangle.MergeRectangles(filledRect, prevScissor.Value) : filledRect;
            if ((clipRect.Width <= 0) || (clipRect.Height <= 0)) { return; }
            UISystem.Renderer.SetScissorRegion(clipRect);

            // draw the fill textures over the entire slider, using the filled track source rect
            DrawWithStateInterpolation((state, alpha) => DrawFilledTrackState(state, boundingRect, alpha));

            // restore scissor region
            if (prevScissor.HasValue) { UISystem.Renderer.SetScissorRegion(prevScissor.Value); }
            else { UISystem.Renderer.ClearScissorRegion(); }
        }

        // cached framed textures with the filled track source rect
        Dictionary<(FramedTexture, Rectangle), FramedTexture>? _filledTrackFramedTextures;

        /// <summary>
        /// Draw the fill textures of a given state, using the filled track source rect (if defined for this state).
        /// </summary>
        /// <param name="state">State to draw.</param>
        /// <param name="boundingRect">Slider bounding rect.</param>
        /// <param name="alpha">Opacity factor.</param>
        void DrawFilledTrackState(EntityState state, Rectangle boundingRect, float alpha)
        {
            // get filled track source rect
            var sourceRect = StyleSheet.GetProperty<Rectangle?>("FilledTrackSourceRect", state, null, OverrideStyles);
            if (!sourceRect.HasValue) { return; }

            // get color
            var color = GetStateTintColor(state, alpha);
            if (color.A == 0) { return; }

            // get effect
            var effectId = StyleSheet.GetProperty<string>("EffectIdentifier", state, null, OverrideStyles);

            // draw stretch texture
            var stexture = StyleSheet.GetProperty<StretchedTexture>("FillTextureStretched", state, null, OverrideStyles);
            if (stexture != null)
            {
                DrawUtils.Draw(UISystem.Renderer, effectId, stexture, boundingRect, color, UISystem.SystemStyleSheet.DefaultTexture, sourceRect.Value);
            }

            // draw framed texture
            var ftexture = StyleSheet.GetProperty<FramedTexture>("FillTextureFramed", state, null, OverrideStyles);
            if (ftexture != null)
            {
                _filledTrackFramedTextures ??= new();
                var key = (ftexture, sourceRect.Value);
                if (!_filledTrackFramedTextures.TryGetValue(key, out var filledTexture))
                {
                    filledTexture = ftexture.WithSourceRect(sourceRect.Value);
                    _filledTrackFramedTextures[key] = filledTexture;
                }
                DrawUtils.Draw(UISystem.Renderer, effectId, filledTexture, boundingRect, color, UISystem.SystemStyleSheet.TextureScale, UISystem.SystemStyleSheet.DefaultTexture);
            }
        }

        /// <inheritdoc/>
        internal override void DoInteractions(InputState inputState)
        {
            // do base interactions
            base.DoInteractions(inputState);

            // special case - max value is 0
            if (ValueRange <= 0) 
            { 
                return; 
            }

            // select value via mouse
            if (inputState.LeftMouseDown)
            {
                // get default steps count and step size
                var stepsCount = (int)StepsCount;
                var valueRange = ValueRange;
                if (stepsCount == 0) { stepsCount = valueRange; }
                var stepSize = valueRange / stepsCount;
                
                // get value in percent
                float valuePercent = (Orientation == Orientation.Horizontal) ?
                    (((float)inputState.MousePosition.X - LastInternalBoundingRect.Left) / (float)LastInternalBoundingRect.Width) :
                    (((float)inputState.MousePosition.Y - LastInternalBoundingRect.Top) / (float)LastInternalBoundingRect.Height);
                if (float.IsNaN(valuePercent)) { valuePercent = 0f; }
                if (valuePercent < 0f) { valuePercent = 0f; }
                if (valuePercent > 1f) {  valuePercent = 1f; }
                if (((Orientation == Orientation.Horizontal) && FlippedDirection) || 
                    ((Orientation == Orientation.Vertical) && !FlippedDirection)) 
                { 
                    valuePercent = 1f - valuePercent; 
                }
                // use double and clamp, since float can't represent big ranges precisely and may exceed max value
                long relativeValue = (long)(Math.Round(((double)valuePercent * valueRange) / stepSize) * stepSize);
                Value = (int)Math.Clamp(MinValue + relativeValue, MinValue, MaxValue);
            }
        }

        /// <inheritdoc/>
        internal override void DoFocusedEntityInteractions(InputState inputState)
        {
            // call base class to trigger events
            base.DoFocusedEntityInteractions(inputState);

            // move value via keyboard - horizontal
            if (Orientation == Orientation.Horizontal)
            {
                if (inputState.KeyboardInteraction == Drivers.KeyboardInteractions.MoveLeft)
                {
                    ValueSafe -= KeyboardStep;
                }
                if (inputState.KeyboardInteraction == Drivers.KeyboardInteractions.MoveRight)
                {
                    ValueSafe += KeyboardStep;
                }
            }
            else
            {
                if (inputState.KeyboardInteraction == Drivers.KeyboardInteractions.MoveUp)
                {
                    ValueSafe += KeyboardStep;
                }
                if (inputState.KeyboardInteraction == Drivers.KeyboardInteractions.MoveDown)
                {
                    ValueSafe -= KeyboardStep;
                }
            }
        }

        /// <inheritdoc/>
        internal override void PerformMouseWheelScroll(int val)
        {
            if (MouseWheelStep != 0)
            {
                if (val > 0)
                {
                    Value = Math.Clamp(Value + MouseWheelStep, MinValue, MaxValue);
                }
                if (val < 0)
                {
                    Value = Math.Clamp(Value - MouseWheelStep, MinValue, MaxValue);
                }
            }
        }

        /// <inheritdoc/>
        protected override void Update(float dt)
        {
            base.Update(dt);
            if (AutoSetRange)
            {
                SetAutoRange();
            }
            UpdateHandle(dt);
        }

        /// <summary>
        /// Auto set slider min, max, and steps count.
        /// </summary>
        protected virtual void SetAutoRange()
        {
            MinValue = 0;
            if (Orientation == Orientation.Horizontal)
            {
                MaxValue = Math.Max(LastBoundingRect.Width, 10);
            }
            else
            {
                MaxValue = Math.Max(LastBoundingRect.Height, 10);
            }
            StepsCount = (uint)MaxValue;
        }

        /// <summary>
        /// Update slider handle offset.
        /// </summary>
        protected virtual void UpdateHandle(float dt)
        {
            // not visible? skip
            if (!IsCurrentlyVisible()) { return; }

            // special case - no value range
            if (ValueRange <= 0)
            {
                Handle.Visible = false;
                return;
            }
            Handle.Visible = true;

            // get relative value
            int relativeValue = Value - MinValue;

            // set horizontal handle position
            if (Orientation == Orientation.Horizontal)
            {
                var offsetX = FlippedDirection ?
                    (int)((1f - (float)relativeValue / ValueRange) * LastInternalBoundingRect.Width) :
                    (int)(((float)relativeValue / ValueRange) * LastInternalBoundingRect.Width);
                float newOffset = offsetX - Handle.LastBoundingRect.Width / 2;
                _currHandleOffset = InterpolateHandlePosition ?
                    MathUtils.Lerp(_currHandleOffset, newOffset, dt * HandleInterpolationSpeed) : newOffset;
                Handle.Offset.X.SetPixels((int)_currHandleOffset);
            }
            // set vertical handle position
            else
            {
                var offsetY = FlippedDirection ?
                    (int)(((float)relativeValue / ValueRange) * LastInternalBoundingRect.Height) :
                    (int)((1f - (float)relativeValue / ValueRange) * LastInternalBoundingRect.Height);
                float newOffset = offsetY - Handle.LastBoundingRect.Height / 2;
                _currHandleOffset = InterpolateHandlePosition ?
                    MathUtils.Lerp(_currHandleOffset, newOffset, dt * HandleInterpolationSpeed) : newOffset;
                Handle.Offset.Y.SetPixels((int)_currHandleOffset);
            }
        }

        /// <inheritdoc/>
        protected override MeasureVector GetDefaultEntityTypeSize()
        {
            var ret = new MeasureVector();
            if (Orientation == Orientation.Horizontal)
            {
                ret.X.SetPercents(100f);
                ret.Y.SetPixels(16);
            }
            else
            {
                ret.Y.SetPercents(100f);
                ret.X.SetPixels(16);
            }
            return ret;
        }
    }
}
