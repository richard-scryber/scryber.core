using System.Linq;
using System.Collections.Generic;
using Scryber.Components;
using Scryber.Drawing;
using Scryber.Styles;

namespace Scryber.PDF.Layout;

public class LayoutEngineInput : LayoutEngineFormField
{

    /// <summary>
    /// The text laid out in place of an empty value - a non-breaking space, which is not collapsed away
    /// </summary>
    protected const string EmptyValueProxy = "\u00A0";

    /// <summary>
    /// The character a password field's appearance shows for each character of its value
    /// </summary>
    protected const char PasswordBullet = '\u2022';

    protected Size InputSize;
    protected bool HasText = false;
    
    public LayoutEngineInput(FormInputField field, IPDFLayoutEngine parent)
        : base(field, parent)
    {
        this.ShouldProxyText = false;
        this.ShouldAddXObject = false; //We will do this for the actual text
    }

    protected override void DoLayoutComponent()
    {
        //stretched to the width of a flex column, it has the width of the column
        FormFieldSizing.ApplyFillWidth(this.FullStyle, this.DocumentLayout);

        var size = this.CalculateInputSize();
        this.FullStyle.Size.Width = size.Width;
        this.FullStyle.Size.Height = size.Height;
        
        this.InputSize = size;

        //An empty value has no text content, so nothing would build the field's own xObject (and the widget
        //would have no appearance and be left out). Lay out a single non-breaking space in its place - the
        //widget's /V was already captured when it was registered, so it stays empty.
        bool proxyEmpty = string.IsNullOrEmpty(this.Field.Value);
        if (proxyEmpty)
            this.Field.Value = EmptyValueProxy;

        //A password is shown as bullets, never as its value (PDF 32000 Table 228, the Password flag)
        string password = null;
        if (!proxyEmpty && (this.Field.Options & FormFieldOptions.Password) == FormFieldOptions.Password)
        {
            password = this.Field.Value;
            this.Field.Value = new string(PasswordBullet, password.Length);
        }

        try
        {
            base.DoLayoutComponent();
        }
        finally
        {
            //blank the text rather than setting the value back to empty, which would take the text
            //out of the component tree - and the laid out xObject still belongs to it.
            if (proxyEmpty)
            {
                foreach (var literal in this.Field.Contents.OfType<TextLiteral>())
                    literal.Text = string.Empty;
            }
            else if (null != password)
            {
                foreach (var literal in this.Field.Contents.OfType<TextLiteral>())
                    literal.Text = password;
            }
        }

        //For an input we extract the padding and 
        if (null != this.Result)
        {
            var pos = this.FullStyle.CreatePostionOptions(true);
            
            var rect = new Rect(0,0,this.Result.Width,this.Result.Height);

            var offset = Point.Empty;

            if (null != this.Line)
            {
                offset = new Point(this.Line.Width - this.Result.Width, this.Line.OffsetY);
            }

            rect.X += pos.Padding.Left;
            rect.Y += pos.Padding.Top;
            rect.Width -= pos.Padding.Left + pos.Padding.Right;
            rect.Height -= pos.Padding.Top + pos.Padding.Bottom;
             
            
            this.Result.ClipRect = rect;
            this.Result.PositionOptions.ViewPort = new Rect(Point.Empty, rect.Size);
            
            //var region = this.Result.ChildContainer as PDFLayoutPositionedRegion;
            
            
            
            this.RegisterAppearances(this.Result, pos, offset);
        }
    }

    /// <summary>
    /// A text field (text, password, text area) has its normal appearance only. Readers other than Acrobat never
    /// show a text field's rollover or down appearance, and a copy of the normal one adds nothing - :hover and
    /// :active are not drawn for text fields, for now.
    /// </summary>
    protected override bool WritesStateAppearances
    {
        get { return false; }
    }

    #region protected virtual Size CalculateInputSize()
    /// <summary>
    /// Returns the calculated size of the input field including any padding.
    /// </summary>
    /// <returns></returns>
    protected virtual Size CalculateInputSize()
    {
        var pos = this.FullStyle.CreatePostionOptions(false);
        Unit w =Unit.Empty;
        Unit h = Unit.Empty;
        bool hasW = false;
        bool hasH = false;
        
        if (pos.Width.HasValue)
        {
            w = pos.Width.Value;
            hasW = true;
            
            if (pos.Height.HasValue)
            {
                h = pos.Height.Value;
                return new Size(w, h);
            }
        }
        else if (pos.Height.HasValue)
        {
            h = pos.Height.Value;
            hasH = true;
        }

        var lines = GetProxyLines(pos);
        Unit maxW = Unit.Empty;
        Unit maxH = Unit.Empty;
        var textOpts = this.FullStyle.CreateTextOptions();
        
        var prevFont = this.Context.Graphics.CurrentFont;
        
        //Set the font that will be used for the measurement
        this.Field.Document.GetFontResource(textOpts.Font, true, true);
        this.Context.Graphics.SetCurrentFont(textOpts.Font);
        
        //enumerate each line, and calculate the maximum width and total height
        foreach (var line in lines)
        {
            var lineSize = this.Context.Graphics.MeasureString(line, 0, 
                this.Context.Graphics.ContainerSize, textOpts, 
                out var fitted, out var appendChar);
            if(lineSize.Width > maxW)
                maxW = lineSize.Width;
            if(lineSize.Height < textOpts.GetLineHeight())
                lineSize.Height = textOpts.GetLineHeight();
                
            
            maxH += lineSize.Height;
        }
        
        //if we have padding then this should be added to the required size
        maxW += pos.Padding.Left + pos.Padding.Right;
        maxH += pos.Padding.Top + pos.Padding.Bottom;
        
        if(!hasH)
            h = maxH;
        
        if(!hasW)
            w = maxW;
        
        if(pos.MaximumHeight.HasValue && h > pos.MaximumHeight.Value)
            h = pos.MaximumHeight.Value;
        
        if(pos.MaximumWidth.HasValue && w > pos.MaximumWidth.Value)
            w = pos.MaximumWidth.Value;
        
        if(pos.MinimumHeight.HasValue && h < pos.MinimumHeight.Value)
            h = pos.MinimumHeight.Value;
        
        if(pos.MinimumWidth.HasValue && w < pos.MinimumWidth.Value)
            w = pos.MinimumWidth.Value;
        
        //the width includes the padding (added to a measured width above) - the box is drawn at this width

        //explicitly set the actual width and height.
        pos.Width = w;
        pos.Height = h;
        //clear the mins and maxes
        pos.MaximumWidth = null;
        pos.MaximumHeight = null;
        pos.MinimumWidth = null;
        pos.MinimumHeight = null;
        
        //restore the last font if set
        if (null != prevFont)
            this.Context.Graphics.SetCurrentFont(prevFont);
        
        //return as our required size.
        return new Size(w, h);
        
    }

    /// <summary>
    /// Returns the text that should be measured for an input or text area,
    /// to match the rows and cols, or size values on the field. Each character is a zero - a browser makes a
    /// field size (or cols) times the width of the font's '0' wide, the CSS 'ch' unit.
    /// </summary>
    /// <param name="pos">The current position options</param>
    /// <returns></returns>
    private ICollection<string> GetProxyLines(PDFPositionOptions pos)
    {
        List<string> all = new List<string>();
        if (this.Field is Html.Components.HTMLTextArea textArea)
        {
            int cols = textArea.Cols <= 0 ? 20 : textArea.Cols;
            int rows = textArea.Rows <= 0 ? 2 : textArea.Rows;
            for (var r = 0; r < rows; r++)
            {
                all.Add(new string('0', cols));
            }
            return all;
        }
        else
        {
            int size = this.Field.Size <= 0 ? 20 : this.Field.Size;
            
            return new string[]
            {
                new string('0', size)
            };
        }
    }
    
    #endregion

    protected override void DoLayoutTextComponent(ITextComponent text, Style style)
    {
        var pos = this.FullStyle.CreatePostionOptions(true);
        HasText = true;
        //We want to create or XObjectBlock here
        var block = this.Context.DocumentLayout.CurrentPage.LastOpenBlock();
        var region = block.CurrentRegion;
        
        PDFPositionOptions inline = new PDFPositionOptions();
        inline.PositionMode = PositionMode.Static;
        inline.DisplayMode = DisplayMode.Inline;
        inline.ColumnCount = 1;
        inline.FillWidth = true; //We have an explicit height.
        inline.OverflowAction = OverflowAction.Clip;
        inline.Width = this.InputSize.Width;
        inline.Height = this.InputSize.Height;
        inline.Padding = pos.Padding;

        var xObjRegion = this.BeginNewXObjectRegionForChild(inline, text, style);
        this.Line = region.CurrentItem as PDFLayoutLine;
        var chars = string.Empty;
        var restore = false;

        var literal = text as TextLiteral;
        if (null != literal)
        {
            chars = literal.Text;
            //literal.Text = string.Empty;
            //restore = true;
        }
        
        base.DoLayoutTextComponent(text, style);
        

        if (restore)
        {
            literal.Text = chars;
        }

        if (xObjRegion.CurrentItem != null)
            xObjRegion.CurrentItem.Close();
        if(xObjRegion.IsClosed == false)
            xObjRegion.Close();

        if (region.CurrentItem == null)
            region.BeginNewLine(this.InputSize.Height.PointsValue);
        
        var line = (PDFLayoutLine)region.CurrentItem;
        
        var run = line.AddXObjectRun(this, text, xObjRegion, inline, style);
        xObjRegion.ExcludeFromOutput = true;
        this.Result = run;

    }
}