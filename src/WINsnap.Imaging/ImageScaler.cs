using OpenCvSharp;
using WINsnap.Core.Imaging;

namespace WINsnap.Imaging;

public static class ImageScaler
{
    /// <summary>Amplia com interpolação cúbica e acrescenta uma margem que repete a borda.</summary>
    public static PixelBuffer Enlarge(PixelBuffer image, double scale, int margin)
    {
        using var source = Mat.FromPixelData(image.Height, image.Width, MatType.CV_8UC4, image.Data);
        using var target = new Mat();
        Cv2.Resize(source, target, new Size(0, 0), scale, scale, InterpolationFlags.Cubic);
        if (margin > 0) Cv2.CopyMakeBorder(target, target, margin, margin, margin, margin, BorderTypes.Replicate);
        var result = new PixelBuffer(target.Width, target.Height);
        System.Runtime.InteropServices.Marshal.Copy(target.Data, result.Data, 0, result.Data.Length);
        return result;
    }
}
