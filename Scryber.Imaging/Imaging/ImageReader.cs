using System.IO;
using Scryber.Drawing;

namespace Scryber.Imaging
{
    /// <summary>
    /// Converts binary data for *RASTER* images into a Scryber.Drawing.ImageData instance. Use the factory method ImageReader.Create() to instantiate.
    /// The format is detected from the data, and the image is decoded with TFM.Imaging in the same
    /// form the image factories produce.
    /// </summary>
    public class ImageReader
    {

        protected ImageReader()
        {
        }

        /// <summary>
        /// Reads an image from its bytes.
        /// </summary>
        /// <param name="name">The name the image is known by, for messages.</param>
        /// <param name="data">The whole image file. The image data may refer to it, so it must not change afterwards.</param>
        /// <param name="compress">Kept for compatibility. Images are always written compressed: in their
        /// original encoding where a PDF can hold it, otherwise with the document's compression.</param>
        public ImageData ReadData(string name, byte[] data, bool compress)
        {
            return ImageFactoryBase.DecodeImageData(data, name);
        }

        /// <summary>
        /// Reads an image from the rest of a stream.
        /// </summary>
        /// <param name="name">The name the image is known by, for messages.</param>
        /// <param name="stream">The image file, read from its current position to the end.</param>
        /// <param name="compress">Kept for compatibility; see <see cref="ReadData"/>.</param>
        public ImageData ReadStream(string name, Stream stream, bool compress)
        {
            return ImageFactoryBase.DecodeImageData(ImageFactoryBase.ReadToEnd(stream), name);
        }

        public static ImageReader Create()
        {
            return new ImageReader();
        }
    }
}
