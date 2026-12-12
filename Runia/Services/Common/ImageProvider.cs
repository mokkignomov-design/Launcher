using System;
using System.IO;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Runia.Services.Common
{
    public interface IImageProvider
    {
        IImage? CreateImageSource(string localPath, int decodeWidth = 0);
    }

    public sealed class ImageProvider : IImageProvider
    {
        public IImage? CreateImageSource(string localPath, int decodeWidth = 0)
        {
            if (string.IsNullOrWhiteSpace(localPath) || !File.Exists(localPath)) return null;

            try
            {
                using var stream = File.OpenRead(localPath);
                return new Bitmap(stream);
            }
            catch
            {
                return null;
            }
        }
    }
}
