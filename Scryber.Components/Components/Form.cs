using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Scryber.Drawing;
using Scryber.Styles;
using Scryber.PDF;

namespace Scryber.Components
{
    [PDFParsableComponent("Form")]
    public class Form : Panel
    {

        [PDFElement()]
        [PDFArray(typeof(Component))]
        public override ComponentList Contents
        {
            get
            {
                return base.Contents;
            }
        }

        protected PDFAcrobatFormEntry FormEntry { get; set; }

        /// <summary>
        /// The URL a submit-behaviour field within this form should submit to. A generic PDF
        /// forms concept (not HTML-specific) - PDFSubmitFormAction doesn't care whether the form
        /// came from HTML markup or native XML, so this lives on the base Form rather than HTMLForm.
        /// </summary>
        [PDFAttribute("action")]
        public string Action { get; set; }

        /// <summary>
        /// "get" or "post" (matching HTML's own form method values) - "post" (the HTML default)
        /// if not set. Only "get" is checked for specifically; anything else submits as post.
        /// </summary>
        [PDFAttribute("method")]
        public string Method { get; set; }

        public Form() : this(ObjectTypes.Form)
        {

        }

        protected Form(ObjectType type)
            : base(type)
        {

        }


        public bool RegisterField(IPDFFormField field, PDFLayoutContext context)
        {
            if (null == this.FormEntry)
                throw new PDFLayoutException("This forms artefact has not been registered");

            return this.FormEntry.RegisterField(field, context);

        }

        private string _fieldName;

        /// <summary>
        /// The partial field name of this form in the PDF - every field in it is named form.field. The name, or an id
        /// from the template, or a generated form1, form2... without the document stem, so it is the same each time
        /// the document is generated. (A generated id has the stem, which changes each time.)
        /// </summary>
        public virtual string GetFormFieldName()
        {
            if (null == _fieldName)
            {
                if (!string.IsNullOrEmpty(this.Name))
                    _fieldName = this.Name;
                else if (this.HasID && !IsGeneratedID(this.ID))
                    _fieldName = this.ID;
                else
                    _fieldName = this.GetIncrementID(ObjectTypes.Form, false);
            }
            return _fieldName;
        }

        private bool IsGeneratedID(string id)
        {
            var stem = this.Document?.DocumentIdentifierPrefix;
            return !string.IsNullOrEmpty(stem) && id.StartsWith(stem, StringComparison.Ordinal);
        }

        protected override void DoRegisterArtefacts(PDFLayoutContext context, PDFArtefactRegistrationSet set, Style fullstyle)
        {
            var name = this.GetFormFieldName();

            //Two forms with the same name are one form to a reader - their fields with the same names become one
            //field, sharing a value. Most likely from documents combined with frames, where each has its own form1.
            if (context.DocumentLayout.Artefacts.TryGetCollection(PDFArtefactTypes.AcrobatForms, out var existing)
                && existing is PDFAcrobatFormFieldCollection forms)
            {
                var other = forms.Fields.OfType<PDFAcrobatFormEntry>()
                    .FirstOrDefault(f => !ReferenceEquals(f.Owner, this) && string.Equals(f.Name, name, StringComparison.Ordinal));

                if (null != other)
                {
                    var msg = "The form '" + this.UniqueID + "' has the same PDF field name '" + name + "' as another form in the document, " +
                              "so a PDF reader would treat their fields as one form, and fields with the same name as one field sharing a value. " +
                              "Give each form its own name or id attribute.";

                    if (context.Conformance == ParserConformanceMode.Strict)
                        throw new PDFLayoutException(msg);

                    context.TraceLog.Add(TraceLevel.Error, "AcroForms", msg);
                }
            }

            var entry = new PDF.PDFAcrobatFormEntry(name) { Owner = this };
            context.DocumentLayout.RegisterCatalogEntry(context, PDFArtefactTypes.AcrobatForms, entry);
            this.FormEntry = entry;

            base.DoRegisterArtefacts(context, set, fullstyle);
        }

        protected override Style GetBaseStyle()
        {
            var style = base.GetBaseStyle();
            style.Position.DisplayMode = DisplayMode.Block;
            style.Size.FullWidth = true;
            style.Margins.Bottom = Unit.Em(0.5);
            
            return style;
        }
    }
}
