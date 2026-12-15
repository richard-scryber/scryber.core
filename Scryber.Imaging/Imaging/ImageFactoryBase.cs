using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml;
using Scryber.Drawing;
using Scryber.Imaging.Formatted;


namespace Scryber.Imaging
{
    public abstract class ImageFactoryBase : IPDFImageDataFactory
    {
        public bool ShouldCache
        {
            get;
        }

        public Regex Match { get; }
        
        public MimeType ImageType { get; }
        
        public string Name { get; }
        
        public ImageFactoryBase(Regex match, MimeType type, string name, bool shouldCache)
        {
            this.Match = match ?? throw new ArgumentNullException(nameof(match));
            this.ImageType = type ?? MimeType.Empty;
            this.Name = name;
            this.ShouldCache = shouldCache;
        }

        public virtual bool IsMatch(string forPath)
        {
            return this.Match.IsMatch(forPath);
        }
        
        public virtual ImageData LoadImageData(IDocument document, IComponent owner, string path)
        {
            if (null != document && document is IResourceRequester resourceRequester)
            {
                return GetProxyImageData(document, resourceRequester, owner, path);
            }
            else
            {
                var data = this.DoLoadImageDataAsync(document, owner, path).Result;
                return data;
            }
        }

        public virtual async Task<ImageData> LoadImageDataAsync(IDocument document, IComponent owner, string path)
        {
            if (null != document && document is IResourceRequester resourceRequester)
            {
                return GetProxyImageData(document, resourceRequester, owner, path);
            }
            else
            {
                return await this.DoLoadImageDataAsync(document, owner, path);
            }
        }

        public virtual ImageData LoadImageData(IDocument document, IComponent owner, byte[] rawData, MimeType type)
        {
            if (!this.ImageType.Equals(type))
                throw new NotSupportedException(
                    "This image factory can only load images of type " + this.ImageType + " The mime-type " + type +
                    "does not match");

            return this.DoLoadRawImageData(document, owner, rawData, type);
        }

        /// <summary>
        /// Converts the binary data of the image into a known ImageData instance, e.g. SVGImageData. Base method is not implemented.
        /// </summary>
        /// <param name="document"></param>
        /// <param name="owner"></param>
        /// <param name="rawData"></param>
        /// <param name="type"></param>
        /// <returns></returns>
        /// <exception cref="NotImplementedException">If this method is not implemented by inheriting instance then an exception will be thrown.</exception>
        protected virtual ImageData DoLoadRawImageData(IDocument document, IComponent owner, byte[] rawData,
            MimeType type)
        {
            throw new NotImplementedException("Inheritors should override LoadRawImageData to load images from raw data in the format they expect.");
        }

        
        protected virtual async Task<ImageData> DoLoadImageDataAsync(IDocument document, IComponent owner, string path)
        {
            Stream stream = null;
            ImageData data = null;
            try
            {
                if (Uri.IsWellFormedUriString(path, UriKind.Absolute))
                {
                    stream = await LoadDataFromUriAsync(path);
                }
                else if (System.IO.Path.IsPathRooted(path))
                {
                    stream = await LoadDataFromFileAsync(path);
                }

                if (stream != null)
                    data = DoDecodeImageData(stream, document, owner, path);

            }
            catch (Exception ex)
            {
                if (null == document || document.ConformanceMode == ParserConformanceMode.Strict)
                    throw new System.IO.IOException("Could not load the image for component " + (owner == null ? "UNKNOWN" : owner.ID) + ". See the inner exception for more details", ex);
                else
                    document.TraceLog.Add(TraceLevel.Error, "Imaging", " Could not load the image for component " + (owner == null ? "UNKNOWN" : owner.ID) + " from path: " + path, ex);
            }

            return data;

        }

        protected virtual ImageData GetProxyImageData(IDocument document, IResourceRequester requester, IComponent owner, string path)
        {
            var callback = new RemoteRequestCallback((comp, request, asyncStream) =>
            {
                if (null == asyncStream && request.IsCompleted)
                    //no stream to decode - will happen if there is a cache hit for the image
                    return request.IsSuccessful;
                else
                {
                    object asyncData = null;
                    Exception error = null;
                    try
                    {
                        asyncData = this.DoDecodeImageData(asyncStream, document, comp, path);
                    }
                    catch (Exception ex)
                    {
                        error = ex;
                        asyncData = null;
                    }
                    
                    request.CompleteRequest(asyncData, asyncData != null, error);
                    return request.IsSuccessful;
                }
            });
            
            var cacheDuration = this.ShouldCache ? Scryber.Caching.PDFCacheProvider.DefaultCacheDuration : Scryber.Caching.PDFCacheProvider.NoCacheDuration;
            var req = requester.RequestResource(Scryber.PDF.Resources.PDFResource.XObjectResourceType, path, cacheDuration, callback, owner, this);

            return new ImageDataProxy(req, path);
        }

        protected virtual async Task<Stream> LoadDataFromUriAsync(string path)
        {
            var httpClient = GetHttpClient();
            var disposeClient = false;

            if (null == httpClient)
            {
                httpClient = new HttpClient();
                disposeClient = true;
            }

            try
            {
                var result = await httpClient.GetStreamAsync(path);

                return result;
            }
            finally
            {
                if (disposeClient)
                    httpClient.Dispose();
            }
        }

        protected virtual HttpClient GetHttpClient()
        {
            return Scryber.ServiceProvider.GetService<HttpClient>();
        }
        
        /// <summary>
        /// Runs syncronously, but matches the pattern and can be overriden to perform any async operation
        /// </summary>
        /// <param name="path"></param>
        /// <returns></returns>
        protected virtual Task<Stream> LoadDataFromFileAsync(string path)
        {
            Stream stream = new System.IO.FileStream(path, FileMode.Open, FileAccess.Read);
            return Task.FromResult(stream);
        }

        /// <summary>
        /// Method all inheritors should implement to return data decoded into a known ImageDataInstance. e.g. SVGImageData
        /// </summary>
        /// <param name="stream"></param>
        /// <param name="owner"></param>
        /// <param name="path"></param>
        /// <returns></returns>
        protected virtual ImageData DoDecodeImageData(System.IO.Stream stream, IDocument document, IComponent owner,
            string path)
        {
            throw new NotImplementedException("Inheritors should override DoDecodeImageData to load images from raw data in the format they expect.");
        }

        


        /// <summary>
        /// Decodes an image with TFM.Imaging into PDF image data, with its EXIF metadata. A file
        /// that cannot be decoded raises a <see cref="PDFImageFormatException"/> naming the source,
        /// with the decoder's reason as the inner exception.
        /// </summary>
        /// <param name="data">The whole image file. Encoded output may refer to it, so it must not change afterwards.</param>
        /// <param name="source">The path or name the image is known by, for messages.</param>
        protected internal static ImageData DecodeImageData(ReadOnlyMemory<byte> data, string source)
        {
            TFM.Imaging.DecodedImage decoded;
            try
            {
                decoded = TFM.Imaging.ImageDecoder.Decode(data);
            }
            catch (TFM.Imaging.ImagingException ex)
            {
                throw new PDFImageFormatException("The image '" + source + "' could not be read: " + ex.Message, ex);
            }

            var result = new PDFDecodedImageData(decoded, source);
            result.ExifMetadata = ImageEXIFExtractor.Extract(decoded.Exif);
            return result;
        }

        /// <summary>
        /// Reads the rest of a stream into memory of its own. Always a copy, never the caller's
        /// buffer: the decoded image can refer to this memory (a JPEG is embedded as it is) and
        /// Scryber caches image data across documents, so it must not change under the cache.
        /// </summary>
        protected internal static ReadOnlyMemory<byte> ReadToEnd(Stream stream)
        {
            if (stream.CanSeek)
            {
                var bytes = new byte[stream.Length - stream.Position];
                stream.ReadExactly(bytes);
                return bytes;
            }

            var copy = new MemoryStream();
            stream.CopyTo(copy);
            return copy.GetBuffer().AsMemory(0, (int)copy.Length);
        }
    }
}
