using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Scryber.PDF.Native;

namespace Scryber.PDF
{
    

    public class PDFAcrobatFormEntry : IPDFFormFieldNode
    {
        public string Name { get; private set; }
        public PDFAcrobatFormFieldEntryList Fields { get; private set; }

        /// <summary>
        /// The component this node was registered for (the form), if any
        /// </summary>
        public IComponent Owner { get; set; }

        /// <summary>
        /// The form this node sits in, if any - a radio group inside a form writes it as its /Parent.
        /// </summary>
        public PDFAcrobatFormEntry ParentForm { get; set; }

        private PDFObjectRef _formRef;

        public PDFAcrobatFormEntry(string name)
        {
            this.Name = name;
            this.Fields = new PDFAcrobatFormFieldEntryList();
        }

        /// <summary>
        /// Returns this form's own object reference, reserving it on first use. A field is written with its page
        /// (before the /AcroForm tree), and must write this as its /Parent - so the number is reserved by whichever
        /// field asks first, and the form's own object is written last, in OutputToPDF.
        /// </summary>
        internal PDFObjectRef GetFormReference(PDFWriter writer)
        {
            if (null == _formRef)
                _formRef = writer.ReserveObject();
            return _formRef;
        }

        private PDFObjectRef _fieldListRef;

        /// <summary>
        /// Returns the reference to an array of this form's own fields, reserving it on first use. A submit or reset
        /// button writes it as its action's /Fields, so the action covers this form only - without /Fields a reader
        /// submits (or resets) every field in the document, the other forms' included. The array is written with the
        /// form's own object, once every field has been written.
        /// </summary>
        internal PDFObjectRef GetFieldListReference(PDFWriter writer)
        {
            if (null == _fieldListRef)
                _fieldListRef = writer.ReserveObject();
            return _fieldListRef;
        }

        public bool RegisterField(IPDFFormField field, PDFLayoutContext context)
        {
            PDFAcrobatFormFieldWidget entry = field.GetFieldEntry(context) as PDFAcrobatFormFieldWidget;

            if (null == entry)
                return false;

            if ((entry.FieldOptions & FormFieldOptions.Radio) == FormFieldOptions.Radio)
            {
                //Every radio sharing a name within this same Form is one group - the canonical
                //PDF structure the group's own /T/FT/Ff/V declared once, each radio just a /Parent
                //kid - not this Form's flat /Kids duplicating /T per radio the way it works for
                //every other (ungrouped) field type.
                var group = this.Fields.OfType<PDFAcrobatRadioGroupEntry>()
                    .FirstOrDefault(g => string.Equals(g.Name, entry.Name, StringComparison.Ordinal));

                if (null == group)
                {
                    group = new PDFAcrobatRadioGroupEntry(entry.Name, entry.FieldOptions);
                    group.ParentForm = this;
                    this.Fields.Add(group);
                }

                group.Fields.Add(entry);
                if (entry is PDFAcrobatFormCheckWidget check)
                    check.Group = group;
            }
            else
            {
                entry.Form = this;
                this.Fields.Add(entry);
            }

            return true;
        }

        public virtual IEnumerable<PDFObjectRef> OutputToPDF(PDFRenderContext context, PDFWriter writer)
        {
            //the kids first - normally already written with their pages, so this just returns their references
            List<PDFObjectRef> children = new List<PDFObjectRef>();
            PDFObjectRef[] result = null;
            
            if(this.Fields.Count > 0)
            {
                foreach (var fld in this.Fields)
                {
                    var child = fld.OutputToPDF(context, writer);
                    if (null != child)
                    {
                        foreach (var oref in child)
                        {
                            children.Add(oref);
                        }
                    }
                }

                //then this form's own object, which each kid already names as its /Parent
                PDFObjectRef parent = this.GetFormReference(writer);
                writer.BeginReservedObject(parent);
                writer.BeginDictionary();
                writer.WriteDictionaryStringEntry("T", this.Name);
                writer.BeginDictionaryEntry("Kids");
                writer.WriteArrayRefEntries(true, children.ToArray());
                writer.EndDictionaryEntry();
                writer.EndDictionary();
                writer.EndObject();
                result = new PDFObjectRef[] { parent };
            }

            //and the list of this form's fields, if a submit or reset button asked for it
            if (null != _fieldListRef)
            {
                writer.BeginReservedObject(_fieldListRef);
                writer.WriteArrayRefEntries(true, children.ToArray());
                writer.EndObject();
            }
            
            return result;
        }
    }
}
