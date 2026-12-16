using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Scryber.PDF.Native;
using Scryber.PDF.Resources;
using Scryber.Drawing;
using Scryber.PDF.Layout;
using Scryber.PDF.Graphics;
using Scryber.Components;
using Scryber.Styles;

namespace Scryber.PDF
{
    public class PDFAcrobatFormFieldWidget : PDFAnnotationEntry, IPDFFormFieldNode
    {
        public string Name { get; set; }

        public string Value { get; set; }

        public string DefaultValue { get; set; }

        public FormFieldOptions FieldOptions { get; set; }

        public FormInputFieldType FieldType { get; set; }
        
        public int MaxLength { get; set; }
        
        /// <summary>
        /// Gets or sets the offset of the field in its parent container.
        /// </summary>
        public Point ContainerOffset { get; set; }
        

        /// <summary>
        /// The choices for a Choice (select/combo/list) field, written as the /Opt array.
        /// Null or empty for any other field type.
        /// </summary>
        public IEnumerable<Scryber.Components.FormFieldOption> Choices { get; set; }

        /// <summary>
        /// The action to fire on activation (e.g. a submit/reset action for a button-behaviour
        /// field). Null for fields with no click behaviour.
        /// </summary>
        public PDFAction Action { get; set; }

        public IEnumerable<IResourceContainer> Resources
        {
            get { return this._states.Values.AsEnumerable<IResourceContainer>(); }
        }

        protected Dictionary<FormFieldAppearanceState, Layout.PDFLayoutXObjectRun> _states;

        /// <summary>
        /// Per-state styles for Over/Down, populated only when a :hover/:active rule actually
        /// matched this field with its own values - drives a colour-only repaint of Normal's box
        /// at output time. Never populated for Normal itself (that's _style).
        /// </summary>
        protected Dictionary<FormFieldAppearanceState, Styles.Style> _stateStyles = new Dictionary<FormFieldAppearanceState, Styles.Style>();

        protected Drawing.Point Location;
        
        protected Drawing.Size Size;
        
        protected Layout.PDFLayoutPage Page;

        protected Styles.Style Style;

        /// <summary>
        /// Whether the reader should regenerate this field's own appearance itself (via the
        /// document-level /NeedAppearances flag) rather than trust our /AP. Pushbuttons now get
        /// a complete, independently laid-out appearance for every state (see
        /// LayoutEngineStatedButton) and readers (Acrobat in particular) were found to ignore or
        /// mis-render that /AP whenever /NeedAppearances was set - so pushbuttons default to not
        /// needing it, everything else still does since only pushbuttons self-render fully.
        /// </summary>
        public bool NeedsAppearances { get; set; }

        /// <summary>
        /// Set when this field is grouped under a shared parent (currently only radio-button
        /// groups, see PDFAcrobatRadioGroupEntry) - the canonical PDF form is for the group to
        /// declare /T, /FT, /Ff and /V once, with each kid writing /Parent instead of duplicating
        /// them. Left null for every other field, which keep declaring their own directly.
        /// </summary>
        public PDFObjectRef Parent { get; set; }

        /// <summary>
        /// The form this field was registered in, if any. The field writes the form as its /Parent, so a reader
        /// builds its full name (form.field) - without it two forms with a field of the same name are one field.
        /// </summary>
        public PDFAcrobatFormEntry Form { get; set; }

        public PDFAcrobatFormFieldWidget(string name, string value, string defaultValue, FormInputFieldType type, FormFieldOptions options)
        {
            this.Name = name;
            this.Value = value;
            this.FieldOptions = options;
            this.FieldType = type;
            this._states = new Dictionary<FormFieldAppearanceState, Layout.PDFLayoutXObjectRun>();
            this.DefaultValue = defaultValue;
            this.NeedsAppearances = (options & FormFieldOptions.Pushbutton) != FormFieldOptions.Pushbutton;
        }

        /// <summary>
        /// Looks at the current position type.
        /// If inline-block looks up the hierarchy for the parent inline block and uses this YOffset as the offset.
        /// This is set from the line alignment, but xObject doesn't receive it, as it is positioned.
        /// </summary>
        /// <param name="xObj"></param>
        /// <returns></returns>
        protected virtual Size GetParentAligmentOffset(PDFLayoutXObjectRun xObj, Style xObjStyle)
        {
            Size parentSize = Size.Empty;
            if (xObj.PositionOptions.DisplayMode == DisplayMode.InlineBlock)
            {
                var posRegion = xObj.Parent.Parent as PDFLayoutPositionedRegion;
                if (posRegion != null && posRegion.AssociatedRun != null)
                    parentSize = new Size(0, posRegion.AssociatedRun.OffsetY);
            }
            if (xObj.PositionOptions.PositionMode == PositionMode.Relative)
            {
                var w = Unit.Zero;
                var h = Unit.Zero;
                StyleValue<Unit> unit;

                if (xObjStyle.TryGetValue(StyleKeys.PositionRightKey, out unit))
                    w+= 0 - unit.Value(xObjStyle);
                //else if(xObjStyle.TryGetValue(StyleKeys.PositionXKey, out unit))
                //    w = unit.Value(xObjStyle);
                
                if(xObjStyle.TryGetValue(StyleKeys.PositionBottomKey, out unit))
                    h = 0 - unit.Value(xObjStyle);
                else if(xObjStyle.TryGetValue(StyleKeys.PositionYKey, out unit))
                    h = unit.Value(xObjStyle);
                
                parentSize.Width += w;
                parentSize.Height += h;
            }

            return parentSize;
        }

        /// <summary>
        /// stateStyle is the state-specific style (from Style.TryGetStyleState) when a :hover/:active
        /// rule matched this field, or null when none did - in which case this state's appearance
        /// just reuses the Normal xObject unchanged, exactly as before this existed.
        /// </summary>
        public void SetAppearance(FormFieldAppearanceState state, PDFLayoutXObjectRun xObject, Layout.PDFLayoutPage page, Styles.Style style, Styles.Style stateStyle = null)
        {
            this._states[state] = xObject;
            if (state == FormFieldAppearanceState.Normal)
                this.Style = style;
            else if (null != stateStyle)
                this._stateStyles[state] = stateStyle;
            this.Page = page;
        }

        

        protected override IEnumerable<PDFObjectRef> DoOutputToPDF(PDFRenderContext context, PDFWriter writer)
        {
            //Get the default font and size required for the DA (default Appearance value)
            PDFLayoutXObjectRun xObject;
            if (!this._states.TryGetValue(FormFieldAppearanceState.Normal, out xObject) || null == xObject)
            {
                context.TraceLog.Add(TraceLevel.Warning, "AcroForms", "The field '" + this.Name + "' has no normal appearance, so it was not included in the document");
                return null;
            }

            var parentRenderBounds = Rect.Empty;
            
            ComponentArrangement arrangement = null;
            var owner = xObject.Owner as Component;
            while (null != owner)
            {
                arrangement = owner.GetFirstArrangement();
                if(null != arrangement)
                    break;
                owner = owner.Parent;
            }

            if (null != arrangement)
                parentRenderBounds = arrangement.RenderBounds;
            
            PDFObjectRef root = writer.BeginObject();

            var font = this.Style.CreateFont();
            //GetResource(..., create:true) only works if this exact font was already registered
            //by something else (its create-fallback goes through the never-implemented
            //FontFactory.GetFontDefinition(string) overload) - GetFontResource is the real,
            //self-sufficient resolver normal text layout uses (see LayoutEngineText).
            var rsrc = ((Document)xObject.Document).GetFontResource(font, true);
            string da = rsrc.Name.ToString() + " " + font.Size.ToPoints().Value.ToString() + " Tf";

            //DA is what a reader falls back to whenever it regenerates a field's appearance itself
            //(e.g. after the user edits the value) - without a colour operator here, that
            //regenerated text always comes out default black regardless of the field's CSS colour.
            if (this.Style.IsValueDefined(Styles.StyleKeys.FillColorKey))
            {
                var color = this.Style.Fill.Color;
                if (color.ColorSpace == ColorSpace.RGB)
                    da += " " + color.Red.ToString() + " " + color.Green.ToString() + " " + color.Blue.ToString() + " rg";
                else if (color.ColorSpace == ColorSpace.G)
                    da += " " + color.Gray.ToString() + " g";
            }

            writer.BeginDictionary();
            writer.WriteDictionaryNameEntry("Subtype", "Widget");
            writer.WriteDictionaryStringEntry("T", this.Name);
            if (null != this.Form)
                writer.WriteDictionaryObjectRefEntry("Parent", this.Form.GetFormReference(writer));
            
            //A password is never stored in the file (PDF 32000 Table 228, the Password flag) - the appearance shows bullets
            bool isPassword = (this.FieldOptions & FormFieldOptions.Password) == FormFieldOptions.Password;
            if (isPassword && (!string.IsNullOrEmpty(this.Value) || !string.IsNullOrEmpty(this.DefaultValue)))
            {
                context.TraceLog.Add(TraceLevel.Message, "AcroForms", "The password field '" + this.Name + "' has a value, which is not written to the document - a password is never stored in a PDF file");
            }
            else
            {
                if (!string.IsNullOrEmpty(this.Value))
                {
                    writer.WriteDictionaryStringEntry("V", this.Value);
                }

                if (!string.IsNullOrEmpty(this.DefaultValue))
                {
                    writer.WriteDictionaryStringEntry("DV", this.DefaultValue);
                }
            }

            writer.WriteDictionaryNumberEntry("Ff", (int)this.FieldOptions);
            if (this.MaxLength > 0)
                writer.WriteDictionaryNumberEntry("MaxLen", this.MaxLength);
            writer.WriteDictionaryStringEntry("DA", da);
            writer.WriteDictionaryNameEntry("FT", GetFieldTypeName(this.FieldType));
            if (null != this.Page && null != this.Page.PageObjectRef)
                writer.WriteDictionaryObjectRefEntry("P", this.Page.PageObjectRef);

            WriteAction(context, writer);

            if (null != this.Choices && this.Choices.Any())
            {
                writer.BeginDictionaryEntry("Opt");
                writer.BeginArray();
                foreach (var choice in this.Choices)
                {
                    writer.BeginArrayEntry();
                    writer.BeginArray();
                    writer.BeginArrayEntry();
                    writer.WriteStringLiteral(choice.Value ?? string.Empty);
                    writer.EndArrayEntry();
                    writer.BeginArrayEntry();
                    writer.WriteStringLiteral(choice.Label ?? string.Empty);
                    writer.EndArrayEntry();
                    writer.EndArray();
                    writer.EndArrayEntry();
                }
                writer.EndArray();
                writer.EndDictionaryEntry();
            }

            //BS - border style. Explicitly zero-width, all style in the AP's
            writer.BeginDictionaryEntry("BS");
            writer.BeginDictionary();
            writer.WriteDictionaryNumberEntry("W", 0);
            writer.EndDictionary();
            writer.EndDictionaryEntry();

            //MK - appearance dictionary
            writer.BeginDictionaryEntry("MK");
            writer.BeginDictionary();

            
            if (this.Style.IsValueDefined(Styles.StyleKeys.BgColorKey))
            {
                WriteInputColor(context, writer, "BG", this.Style.Background.Color);
            }

            //A pushbutton's visible label comes from /MK /CA (its "caption"), not from /V or
            //whatever text happens to be baked into our own /AP - readers that regenerate a
            //pushbutton's appearance (which NeedAppearances invites, and buttons especially
            //tend to get fully self-rendered) look here for what to draw, and draw a blank
            //button without it.
            if ((this.FieldOptions & FormFieldOptions.Pushbutton) == FormFieldOptions.Pushbutton
                && !string.IsNullOrEmpty(this.Value))
            {
                //writer.WriteDictionaryStringEntry("CA", this.Value);
            }

            writer.EndDictionary();
            writer.EndDictionaryEntry();

            //No field self-renders a real /AP, pushbuttons included - of the policies compared
            //(pushbutton /AP + NeedAppearances=false did show real styled buttons everywhere, but
            //this "nothing self-renders, NeedAppearances=true" combination tested as the most
            //reliable overall across Preview/Chrome/Acrobat). xObject.OutputToPDF still runs below
            //regardless (its side effects - Location/Width/Height - are what /Rect is computed
            //from), it's just never wired into a /AP dictionary here.
            bool writeAP = true;
            Rect? clipRect = null;
            
            if (this._states.Count > 0)
            {
                Location = context.Offset;
                var bounds = Rect.Empty;
                
                if (writeAP)
                {
                    writer.BeginDictionaryEntry("AP");
                    writer.BeginDictionary();
                }
                foreach (var kvp in _states)
                {
                    xObject = kvp.Value;
                    FormFieldAppearanceState state = kvp.Key;
                    Location = context.Offset;
                    var prevXclude = xObject.ChildContainer.ExcludeFromOutput;
                    
                    
                    xObject.ChildContainer.ExcludeFromOutput = false;

                    PDFObjectRef oref = xObject.OutputToPDF(context, writer);

                    xObject.ChildContainer.ExcludeFromOutput = prevXclude;
                    
                    if (null != oref)
                    {

                        Size sz = new Drawing.Size(xObject.Width, xObject.Height);
                        if (Size == Size.Empty)
                            Size = sz;
                        else
                        {
                            if (Size.Width < sz.Width)
                                Size.Width = sz.Width;
                            if (Size.Height < sz.Height)
                                Size.Height = sz.Height;
                        }
                        if (writeAP)
                        {
                            var name = GetFieldStateName(kvp.Key);
                            writer.WriteDictionaryObjectRefEntry(name, oref);
                        }

                        //We should have all states starting at the same location no matter what.
                        //Margins are NOT subtracted here - the xObject's own content already
                        //accounts for them (drawing is inset from the box edge by the margin
                        //amount), so /Rect must match the xObject's full, unadjusted Width/Height/
                        //Location exactly - the same values /BBox is written from. Subtracting
                        //margins again here just made /Rect narrower than /BBox, a mismatch
                        //Acrobat renders as a missing/blank appearance (Chrome/Preview tolerated it).
                        this.Location = new Point(xObject.Location.X, xObject.Location.Y);

                        if (xObject.ClipRect.HasValue)
                        {
                            bounds = parentRenderBounds;
                            clipRect = xObject.ClipRect;
                        }
                    }
                }
                if (writeAP)
                {
                    writer.EndDictionary();
                    writer.EndDictionaryEntry();
                }

                if (clipRect != null)
                {
                    Location.X += bounds.X + clipRect.Value.X;
                    Location.Y += bounds.Y + clipRect.Value.Y;
                    Size = clipRect.Value.Size;
                }
                else
                {
                    Location.X += bounds.Location.X;
                    Location.Y += bounds.Location.Y;
                    
                }
                

                PDFReal left = context.Graphics.GetXPosition(Location.X);
                PDFReal top = context.Graphics.GetYPosition(Location.Y);
                PDFReal right = left + context.Graphics.GetXOffset(Size.Width);
                PDFReal bottom = top + context.Graphics.GetYOffset(Size.Height);

                writer.BeginDictionaryEntry("Rect");
                writer.WriteArrayRealEntries(true, left.Value, bottom.Value, right.Value, top.Value);
                writer.EndDictionaryEntry();
            }
            writer.EndDictionary();
            writer.EndObject();
            //context.Offset = new PDFPoint(context.Offset.X, context.Offset.Y + _size.Height);
            return new PDFObjectRef[] { root };
        }

        /// <summary>
        /// A colour-only repaint of Normal's exact box (same geometry, hand-drawn independently
        /// of the layout engine like the checkbox/radio appearances) using a :hover/:active
        /// state's background/border colours, falling back to Normal's own colour for whichever
        /// of the two the state doesn't override. Text content isn't reproduced here - a full
        /// second layout pass per state was explicitly out of scope for this - so Normal remains
        /// the only appearance state that shows the field's value text.
        /// </summary>
        private PDFObjectRef WriteRepaintedAppearance(PDFRenderContext context, PDFWriter writer, PDFLayoutXObjectRun normalXObject, Styles.Style stateStyle, FormFieldAppearanceState state)
        {
            var size = new Drawing.Size(normalXObject.Width, normalXObject.Height);
            var origGraphics = context.Graphics;
            
            var oref = writer.BeginObject();
            writer.BeginStream(oref);

            using (var g = PDFGraphics.Create(writer, false, this.Page, DrawingOrigin.TopLeft, size, context))
            {
                context.Graphics = g;
                var rect = new Rect(0, 0, size.Width, size.Height);
                
                var borders = stateStyle.CreateBorderPen();
                var bg = stateStyle.CreateBackgroundBrush();
                
                PDFLayoutItem.OutputBackground(bg, borders, context, rect);
                
                PDFLayoutItem.OutputBorder(bg, borders, context, rect);
                
                
            }

            var len = writer.EndStream();
            writer.BeginDictionary();
            writer.WriteDictionaryNameEntry("Type", "XObject");
            writer.WriteDictionaryNameEntry("Subtype", "Form");
            writer.BeginDictionaryEntry("BBox");
            writer.WriteArrayRealEntries(true, 0f, 0f, (float)size.Width.PointsValue, (float)size.Height.PointsValue);
            writer.EndDictionaryEntry();
            writer.BeginDictionaryEntry("Length");
            writer.WriteNumberS(len);
            writer.EndDictionaryEntry();
            writer.EndDictionary();
            writer.EndObject();

            context.Graphics = origGraphics;

            return oref;
        }

        /// <summary>
        /// Writes /A inline, mirroring PDFAnnotationLinkEntry's exact pattern - the action's own
        /// OutputToPDF writes its dictionary directly (it returns null rather than an indirect ref).
        /// </summary>
        protected void WriteAction(PDFRenderContext context, PDFWriter writer)
        {
            if (null != this.Action)
            {
                //a submit or reset covers the button's own form only, as in HTML
                if (null != this.Form)
                {
                    if (this.Action is PDFSubmitFormAction submit)
                        submit.FieldsReference = this.Form.GetFieldListReference(writer);
                    else if (this.Action is PDFResetFormAction reset)
                        reset.FieldsReference = this.Form.GetFieldListReference(writer);
                }
                
                writer.BeginDictionaryEntry("A");
                var actionref = this.Action.OutputToPDF(context, writer);
                if (null != actionref)
                    writer.WriteObjectRefS(actionref);
                writer.EndDictionaryEntry();
            }
        }

        protected void WriteInputColor(PDFRenderContext context, PDFWriter writer, string key, Color color)
        {
            writer.BeginDictionaryEntry(key);

            if (color.ColorSpace == ColorSpace.RGB)
                writer.WriteArrayRealEntries(true, color.Red, color.Green, color.Blue);
            else if (color.ColorSpace == ColorSpace.G)
                writer.WriteArrayRealEntries(true, color.Gray);
            else
            {
                writer.BeginArray();
                writer.EndArray();
                context.TraceLog.Add(TraceLevel.Warning, "Output", "The color space " + color.ColorSpace.ToString() + " is not supported in input backgrounds");
            }
            writer.EndDictionaryEntry();
        }

        protected static string GetFieldStateName(FormFieldAppearanceState state)
        {
            switch (state)
            {
                case FormFieldAppearanceState.Normal:
                    return "N";
                case FormFieldAppearanceState.Over:
                    return "R";
                case FormFieldAppearanceState.Down:
                    return "D";
                default:
                    throw new ArgumentOutOfRangeException(nameof(state));
            }
        }

        protected static string GetFieldTypeName(FormInputFieldType type)
        {
            switch (type)
            {
                case FormInputFieldType.Text:
                    return "Tx";
                case FormInputFieldType.Button:
                    return "Btn";
                case FormInputFieldType.Choice:
                    return "Ch";
                case FormInputFieldType.Signature:
                    return "Sig";
                default:
                    throw new ArgumentOutOfRangeException(nameof(type));
            }
        }
    }

    

    /// <summary>
    /// Mixed list of terminal widgets and nested groups (currently only PDFAcrobatRadioGroupEntry)
    /// within a Form's own /Kids - widened from a flat List&lt;PDFAcrobatFormFieldWidget&gt; so a
    /// radio group can nest inside a Form's field list the same way a Form itself nests inside the
    /// AcroForm root's /Fields.
    /// </summary>
    public class PDFAcrobatFormFieldEntryList : List<IPDFFormFieldNode>
    {

    }
}
