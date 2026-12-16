/*  Copyright 2012 PerceiveIT Limited
 *  This file is part of the Scryber library.
 *
 *  You can redistribute Scryber and/or modify 
 *  it under the terms of the GNU Lesser General Public License as published by
 *  the Free Software Foundation, either version 3 of the License, or
 *  (at your option) any later version.
 * 
 *  Scryber is distributed in the hope that it will be useful,
 *  but WITHOUT ANY WARRANTY; without even the implied warranty of
 *  MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 *  GNU Lesser General Public License for more details.
 * 
 *  You should have received a copy of the GNU Lesser General Public License
 *  along with Scryber source code in the COPYING.txt file.  If not, see <http://www.gnu.org/licenses/>.
 * 
 */

//#define USE_IO_COMPRESSION
//#define ADD_ZIPBYTES

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Scryber.PDF
{
    public sealed class PDFDeflateStreamFilter : IStreamFilter
    { 
        private const int BufferLength = 1024;
        public const string DefaultFilterName = "FlateDecode";

        private string _deflateName = DefaultFilterName;
       
        public string FilterName
        {
            get
            {
                return _deflateName;
            }
            set
            {
                _deflateName = value;
            }
        }

        public PDFDeflateStreamFilter()
        {
        }

        public void FilterStream(System.IO.Stream read, System.IO.Stream write)
        {

            if (!(read is System.IO.MemoryStream))
                throw new PDFStreamException(CommonErrors.WriteToOnlySupportedForMemoryStreams);
            //if (!(write is System.IO.MemoryStream))
            //    throw new PDFStreamException(Errors.WriteToOnlySupportedForMemoryStreams);
            byte[] input = (read as System.IO.MemoryStream).ToArray();
            byte[] output = FilterStream(input);
            
            if (null != output && output.LongLength > 0)
            {
                //TODO: Lazy - Use a buffer if length is greater than MaxInt
                if (output.LongLength > (long)int.MaxValue)
                    throw new PDFStreamException("Stream is too long to write in one blob");
                
                write.Write(output, 0, output.Length);
            }
        }

        public byte[] FilterStream(byte[] orig)
        {
            System.IO.MemoryStream inputStream = null;
            System.IO.Compression.DeflateStream compressor = null;
            System.IO.MemoryStream outputStream = null;

            try
            {
                byte[] output;

#if USE_IO_COMPRESSION

                inputStream = new System.IO.MemoryStream(orig);
                outputStream = new System.IO.MemoryStream();

#if ADD_ZIPBYTES
                //Add the zip compression headers
                outputStream.WriteByte((byte)0x78);
                outputStream.WriteByte((byte)0x9c);
#endif
                WriteBytesToLog(orig, "Original data");

                using (compressor = new System.IO.Compression.DeflateStream(outputStream, System.IO.Compression.CompressionMode.Compress , true))
                {
                    inputStream.CopyTo(compressor);
                }
                compressor = null;

                output = outputStream.ToArray();

                WriteBytesToLog(output, "Compressed data");

#else
                //WriteBytesToLog(orig, "Original data");

                PDFDeflateZLib zlib = new PDFDeflateZLib();
                output = zlib.Compress(orig);

                //WriteBytesToLog(output, "Compressed data");
#endif
                //The ZLib algorithm will return null if the data is too short to compress, or would not get any smaller.
                //The stream is still declared as FlateDecode, so it must still be valid zlib data - use stored (uncompressed) blocks.
                if (null == output)
                    return ZLibStored(orig);
                else
                    return output;
            }
            catch (Exception ex)
            {
                throw new PDFException(CommonErrors.CouldNotCompressStreamFilter, ex);
            }
            finally
            {
                if (null != inputStream)
                    inputStream.Dispose();
                if (null != outputStream)
                    outputStream.Dispose();
                if (null != compressor)
                    compressor.Dispose();

                compressor = null;
                outputStream = null;
                inputStream = null;
            }
        }

        /// <summary>
        /// The largest amount of data a single deflate stored block can hold (RFC 1951 3.2.4)
        /// </summary>
        private const int MaxStoredBlockLength = 65535;

        /// <summary>
        /// Wraps the data, without compressing it, in a valid zlib stream (RFC 1950) made of deflate stored blocks (RFC 1951),
        /// so that a reader can always inflate a stream declared as FlateDecode.
        /// </summary>
        /// <param name="orig">The data to wrap</param>
        /// <returns>The zlib stream: a 2 byte header, the stored blocks, and the Adler-32 checksum of the data</returns>
        public static byte[] ZLibStored(byte[] orig)
        {
            if (null == orig)
                orig = new byte[0];

            //each block has a 5 byte header, and there is always at least one (final) block even for empty data.
            int blockCount = Math.Max(1, (orig.Length + MaxStoredBlockLength - 1) / MaxStoredBlockLength);
            byte[] output = new byte[2 + (blockCount * 5) + orig.Length + 4];

            //zlib header - deflate with a 32K window, no preset dictionary, fastest (stored) level. 0x7801 is a multiple of 31.
            int pos = 0;
            output[pos++] = 0x78;
            output[pos++] = 0x01;

            int offset = 0;
            for (int block = 0; block < blockCount; block++)
            {
                int len = Math.Min(MaxStoredBlockLength, orig.Length - offset);
                bool final = block == blockCount - 1;

                output[pos++] = (byte)(final ? 0x01 : 0x00); //BFINAL bit and BTYPE 00 (stored), padded to the byte boundary
                output[pos++] = (byte)(len & 0xFF);
                output[pos++] = (byte)((len >> 8) & 0xFF);
                output[pos++] = (byte)(~len & 0xFF);
                output[pos++] = (byte)((~len >> 8) & 0xFF);

                Array.Copy(orig, offset, output, pos, len);
                pos += len;
                offset += len;
            }

            //Adler-32 of the uncompressed data, most significant byte first
            UInt32 adler = Adler32.Checksum(1, orig, 0, orig.Length);
            output[pos++] = (byte)(adler >> 24);
            output[pos++] = (byte)(adler >> 16);
            output[pos++] = (byte)(adler >> 8);
            output[pos++] = (byte)adler;

            return output;
        }

        private static void WriteBytesToLog(byte[] data, string name)
        {
            var sb = new StringBuilder();
            for(var i = 0; i < data.Length; i++)
            {
                sb.Append(data[i]);
                sb.Append(" ");
            }

            Console.WriteLine(name + ": " + sb.ToString());
        }
    }
}
