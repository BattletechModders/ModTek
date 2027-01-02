using System;
using System.IO;

namespace ModTek.Preloader.Utils;

internal static class PeUtils
{
    // Checks the DOS/PE/Optional headers for a non-empty CLI metadata directory (DataDirectory[14]) without
    // loading the image or throwing BadImageFormatException on native DLLs such as CustomVoices/bass.dll.
    // Throws when the file can't be read: "unreadable" must not be mistaken for "native".
    internal static bool HasManagedMetadata(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 512);
        if (stream.Length < 128)
        {
            return false;
        }

        var header = new byte[512];
        var read = ReadUpTo(stream, header, header.Length);
        if (read < 64 || header[0] != 'M' || header[1] != 'Z')
        {
            return false;
        }

        var peOffset = BitConverter.ToInt32(header, 0x3C);
        if (peOffset < 0)
        {
            return false;
        }

        // Need PE signature (4) + COFF header (20) + OptionalHeader up through DataDirectory[14] (224 for PE32, 240 for PE32+) = 264 bytes.
        byte[] peBuf;
        int peBase;
        if (peOffset + 264 <= read)
        {
            peBuf = header;
            peBase = peOffset;
        }
        else
        {
            if (peOffset + 264 > stream.Length)
            {
                return false;
            }
            stream.Position = peOffset;
            peBuf = new byte[264];
            if (ReadUpTo(stream, peBuf, 264) < 248)
            {
                return false;
            }
            peBase = 0;
        }

        if (peBuf[peBase] != 'P' || peBuf[peBase + 1] != 'E' || peBuf[peBase + 2] != 0 || peBuf[peBase + 3] != 0)
        {
            return false;
        }

        var optOffset = peBase + 24;
        var magic = BitConverter.ToUInt16(peBuf, optOffset);
        int cliDirOffset;
        if (magic == 0x10B) // PE32: DataDirectory starts at +96, index 14 is +96 + 112 = +208
        {
            cliDirOffset = optOffset + 208;
        }
        else if (magic == 0x20B) // PE32+: DataDirectory starts at +112, index 14 is +112 + 112 = +224
        {
            cliDirOffset = optOffset + 224;
        }
        else
        {
            return false;
        }

        if (cliDirOffset + 8 > peBuf.Length)
        {
            return false;
        }

        var cliRva = BitConverter.ToUInt32(peBuf, cliDirOffset);
        var cliSize = BitConverter.ToUInt32(peBuf, cliDirOffset + 4);
        return cliRva != 0 && cliSize != 0;
    }

    private static int ReadUpTo(Stream stream, byte[] buffer, int count)
    {
        var total = 0;
        while (total < count)
        {
            var n = stream.Read(buffer, total, count - total);
            if (n <= 0)
            {
                break;
            }
            total += n;
        }
        return total;
    }
}
