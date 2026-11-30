using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Poyo.EditorToolbox.Editor
{
    internal static class UnityPackageArchive
    {
        private const int BlockSize = 512;
        private const int BufferSize = 81920;
        private const int MaxTextSize = 65536;
        private const long OctalSizeLimit = 1L << 33;
        private const string InvalidGZipPrefix = "unitypackage として読めません: ";

        internal static List<UnityPackageEntry> ReadEntries(string packagePath, Func<float, bool> progress)
        {
            var entries = new Dictionary<string, UnityPackageEntry>(StringComparer.Ordinal);
            using (var file = OpenSource(packagePath))
            {
                ReadArchive(file, progress, (guid, name, size, gzip, buffer) =>
                {
                    if (name != "pathname" && name != "asset")
                    {
                        return false;
                    }

                    if (!entries.TryGetValue(guid, out var entry))
                    {
                        entry = new UnityPackageEntry { guid = guid, isFolder = true };
                        entries.Add(guid, entry);
                    }

                    if (name == "pathname")
                    {
                        var pathname = ReadText(gzip, buffer, size);
                        var lineEnd = pathname.IndexOf('\n');
                        if (lineEnd >= 0)
                        {
                            pathname = pathname.Substring(0, lineEnd);
                        }

                        entry.path = pathname.TrimEnd('\r', '\0').Replace('\\', '/');
                    }
                    else
                    {
                        using (var md5 = MD5.Create())
                        {
                            TransferData(gzip, buffer, size, (bytes, count) =>
                                md5.TransformBlock(bytes, 0, count, null, 0));
                            entry.assetHash = FinishHash(md5);
                        }

                        entry.assetSize = size;
                        entry.isFolder = false;
                    }

                    return true;
                });
            }

            var result = new List<UnityPackageEntry>();
            foreach (var entry in entries.Values)
            {
                if (entry.path != null)
                {
                    result.Add(entry);
                }
            }

            if (result.Count == 0)
            {
                throw new InvalidDataException("unitypackage の中にファイルがありません。");
            }

            result.Sort((left, right) => StringComparer.Ordinal.Compare(left.path, right.path));
            return result;
        }

        internal static void WriteFiltered(string sourcePath, string destinationPath, ICollection<string> includeGuids,
            Func<float, bool> progress)
        {
            var destinationOpened = false;
            try
            {
                using (var source = OpenSource(sourcePath))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(destinationPath)));
                    using (var destination = new FileStream(destinationPath, FileMode.Create, FileAccess.Write,
                        FileShare.None, BufferSize))
                    {
                        destinationOpened = true;
                        using (var output = new GZipStream(destination, CompressionLevel.Fastest))
                        {
                            var header = new byte[BlockSize];
                            var zeroBlocks = new byte[BlockSize * 2];
                            ReadArchive(source, progress, (guid, name, size, input, buffer) =>
                            {
                                if (!includeGuids.Contains(guid))
                                {
                                    return false;
                                }

                                WriteHeader(output, header, guid + "/" + name, size);
                                TransferData(input, buffer, size, (bytes, count) => output.Write(bytes, 0, count));
                                output.Write(zeroBlocks, 0, GetPadding(size));
                                return true;
                            });
                            output.Write(zeroBlocks, 0, zeroBlocks.Length);
                        }
                    }
                }
            }
            catch
            {
                if (destinationOpened)
                {
                    File.Delete(destinationPath);
                }

                throw;
            }
        }

        internal static string ComputeFileHash(string filePath)
        {
            using (var file = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, BufferSize))
            using (var md5 = MD5.Create())
            {
                var buffer = new byte[BufferSize];
                int count;
                while ((count = file.Read(buffer, 0, buffer.Length)) != 0)
                {
                    md5.TransformBlock(buffer, 0, count, null, 0);
                }

                return FinishHash(md5);
            }
        }

        private static string FinishHash(MD5 md5)
        {
            md5.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
            return BitConverter.ToString(md5.Hash).Replace("-", string.Empty).ToLowerInvariant();
        }

        private static FileStream OpenSource(string path)
        {
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize);
        }

        private static void ReadArchive(FileStream file, Func<float, bool> progress,
            Func<string, string, long, GZipStream, byte[], bool> readEntry)
        {
            // NOTE: gzip の識別子を先に調べると、圧縮形式が違うファイルにも同じエラーを返せる。
            if (file.ReadByte() != 0x1f || file.ReadByte() != 0x8b)
            {
                throw new InvalidDataException(InvalidGZipPrefix + "gzip ヘッダーが不正です。");
            }

            file.Position = 0;
            using (var gzip = new GZipStream(file, CompressionMode.Decompress))
            {
                var header = new byte[BlockSize];
                var buffer = new byte[BufferSize];
                string nextName = null;
                long? nextSize = null;
                while (true)
                {
                    ReadExactly(gzip, header, header.Length);
                    if (Array.TrueForAll(header, value => value == 0))
                    {
                        return;
                    }

                    if (progress?.Invoke((float)((double)file.Position / file.Length)) == true)
                    {
                        throw new OperationCanceledException();
                    }

                    var size = ReadHeaderSize(header);
                    var type = (char)header[156];
                    switch (type)
                    {
                        case 'L':
                            nextName = ReadText(gzip, buffer, size).TrimEnd('\0');
                            break;
                        case 'x':
                            ReadPax(gzip, buffer, size, ref nextName, ref nextSize);
                            break;
                        case 'g':
                            TransferData(gzip, buffer, size, null);
                            break;
                        default:
                            var name = nextName ?? ReadHeaderName(header);
                            size = type == '5' ? 0 : nextSize ?? size;
                            nextName = null;
                            nextSize = null;
                            var read = (type == '0' || type == '\0' || type == '7') &&
                                TrySplitName(name, out var guid, out var fileName) &&
                                readEntry(guid, fileName, size, gzip, buffer);
                            if (!read)
                            {
                                TransferData(gzip, buffer, size, null);
                            }

                            break;
                    }

                    ReadExactly(gzip, buffer, GetPadding(size));
                }
            }
        }

        private static string ReadHeaderName(byte[] header)
        {
            var name = ReadHeaderString(header, 0, 100);
            if (Encoding.ASCII.GetString(header, 257, 5) == "ustar")
            {
                var prefix = ReadHeaderString(header, 345, 155);
                if (prefix.Length != 0)
                {
                    return prefix + "/" + name;
                }
            }

            return name;
        }

        private static string ReadHeaderString(byte[] header, int offset, int length)
        {
            var end = Array.IndexOf(header, (byte)0, offset, length);
            return Encoding.UTF8.GetString(header, offset, end < 0 ? length : end - offset);
        }

        private static long ReadHeaderSize(byte[] header)
        {
            var size = 0L;
            try
            {
                if ((header[124] & 0x80) != 0)
                {
                    for (var index = 125; index < 136; index++)
                    {
                        size = checked(size * 256 + header[index]);
                    }

                    return size;
                }

                for (var index = 124; index < 136; index++)
                {
                    var value = header[index];
                    if (value == 0 || value == ' ')
                    {
                        continue;
                    }

                    if (value < '0' || value > '7')
                    {
                        throw new InvalidDataException("tar ヘッダーのサイズが不正です。");
                    }

                    size = checked(size * 8 + value - '0');
                }
            }
            catch (OverflowException ex)
            {
                throw new InvalidDataException("tar ヘッダーのサイズが大きすぎます。", ex);
            }

            return size;
        }

        private static void ReadPax(GZipStream gzip, byte[] buffer, long size, ref string nextName, ref long? nextSize)
        {
            while (size > 0)
            {
                var recordSize = 0L;
                var lengthFieldSize = 0L;
                do
                {
                    ReadExactly(gzip, buffer, 1);
                    lengthFieldSize++;
                    if (buffer[0] == ' ')
                    {
                        break;
                    }

                    var digit = buffer[0] - '0';
                    if (digit < 0 || digit > 9 || recordSize > (long.MaxValue - digit) / 10)
                    {
                        throw new InvalidDataException("PAX レコードの長さが不正です。");
                    }

                    recordSize = recordSize * 10 + digit;
                }
                while (lengthFieldSize < size);

                var bodySize = recordSize - lengthFieldSize;
                if (buffer[0] != ' ' || recordSize > size || bodySize <= 0)
                {
                    throw new InvalidDataException("PAX レコードの長さが不正です。");
                }

                var keySize = (int)Math.Min(5, bodySize);
                ReadExactly(gzip, buffer, keySize);
                var key = Encoding.ASCII.GetString(buffer, 0, keySize);
                var valueSize = bodySize - keySize;
                if (key == "path=" || key == "size=")
                {
                    var value = ReadText(gzip, buffer, valueSize);
                    if (!value.EndsWith("\n", StringComparison.Ordinal))
                    {
                        throw new InvalidDataException("PAX レコードの末尾に改行がありません。");
                    }

                    value = value.Substring(0, value.Length - 1);
                    if (key == "path=")
                    {
                        nextName = value;
                    }
                    else
                    {
                        if (!long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var entrySize))
                        {
                            throw new InvalidDataException("PAX レコードのサイズが不正です。");
                        }

                        nextSize = entrySize;
                    }
                }
                else
                {
                    TransferData(gzip, buffer, valueSize, null);
                }

                size -= recordSize;
            }
        }

        private static bool TrySplitName(string name, out string guid, out string fileName)
        {
            name = name.Replace('\\', '/');
            if (name.StartsWith("./", StringComparison.Ordinal))
            {
                name = name.Substring(2);
            }

            guid = null;
            fileName = null;
            var slash = name.IndexOf('/');
            if (slash != 32 || name.Length == slash + 1)
            {
                return false;
            }

            for (var index = 0; index < slash; index++)
            {
                if (!Uri.IsHexDigit(name[index]))
                {
                    return false;
                }
            }

            guid = name.Substring(0, slash).ToLowerInvariant();
            fileName = name.Substring(slash + 1);
            return true;
        }

        private static void WriteHeader(GZipStream output, byte[] header, string name, long size)
        {
            if (name.Length > 100)
            {
                throw new InvalidDataException("tar ヘッダーに書き込む名前が長すぎます: " + name);
            }

            foreach (var character in name)
            {
                if (character == '\0' || character > 0x7f)
                {
                    throw new InvalidDataException("tar ヘッダーの名前に ASCII で書き込めない文字があります: " + name);
                }
            }

            Array.Clear(header, 0, header.Length);
            Encoding.ASCII.GetBytes(name, 0, name.Length, header, 0);
            Encoding.ASCII.GetBytes("0000644\0", 0, 8, header, 100);
            Encoding.ASCII.GetBytes("0000000\0", 0, 8, header, 108);
            Encoding.ASCII.GetBytes("0000000\0", 0, 8, header, 116);
            if (size < OctalSizeLimit)
            {
                var octal = Convert.ToString(size, 8).PadLeft(11, '0');
                Encoding.ASCII.GetBytes(octal, 0, 11, header, 124);
            }
            else
            {
                header[124] = 0x80;
                for (var index = 135; index >= 128; index--)
                {
                    header[index] = (byte)(size & 0xff);
                    size >>= 8;
                }
            }

            Encoding.ASCII.GetBytes("00000000000\0", 0, 12, header, 136);
            Encoding.ASCII.GetBytes("        ", 0, 8, header, 148);
            header[156] = (byte)'0';
            Encoding.ASCII.GetBytes("ustar\0", 0, 6, header, 257);
            Encoding.ASCII.GetBytes("00", 0, 2, header, 263);

            var checksum = 0;
            foreach (var value in header)
            {
                checksum += value;
            }

            var checksumText = Convert.ToString(checksum, 8).PadLeft(6, '0');
            Encoding.ASCII.GetBytes(checksumText, 0, 6, header, 148);
            header[154] = 0;
            output.Write(header, 0, header.Length);
        }

        private static int GetPadding(long size)
        {
            return (int)((BlockSize - size % BlockSize) % BlockSize);
        }

        private static string ReadText(GZipStream gzip, byte[] buffer, long size)
        {
            // NOTE: パスやサイズの文字列に上限を設け、壊れたヘッダーで大量のメモリを使うのを防ぐ。
            if (size > MaxTextSize)
            {
                throw new InvalidDataException("unitypackage 内のテキストが長すぎます。");
            }

            ReadExactly(gzip, buffer, (int)size);
            return Encoding.UTF8.GetString(buffer, 0, (int)size);
        }

        private static void TransferData(GZipStream gzip, byte[] buffer, long size, Action<byte[], int> consume)
        {
            while (size > 0)
            {
                var count = (int)Math.Min(size, buffer.Length);
                ReadExactly(gzip, buffer, count);
                consume?.Invoke(buffer, count);
                size -= count;
            }
        }

        private static void ReadExactly(GZipStream gzip, byte[] buffer, int count)
        {
            var offset = 0;
            while (offset < count)
            {
                int read;
                try
                {
                    read = gzip.Read(buffer, offset, count - offset);
                }
                catch (InvalidDataException ex)
                {
                    throw new InvalidDataException(InvalidGZipPrefix + ex.Message, ex);
                }

                if (read == 0)
                {
                    throw new InvalidDataException("unitypackage が途中で終わっています。");
                }

                offset += read;
            }
        }
    }
}
