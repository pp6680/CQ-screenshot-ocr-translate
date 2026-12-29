using System.Drawing;
using ShareX.ScreenCaptureLib;

namespace CQApp
{
    /// <summary>框选：用天若 OCR 同款 ShareX 截图库，避免高缩放下放大偏移</summary>
    public static class RegionCapture
    {
        public static Bitmap Capture()
        {
            var options = new RegionCaptureOptions
            {
                ShowMagnifier = false,
                UseSquareMagnifier = false,
                MagnifierPixelCount = 15,
                MagnifierPixelSize = 10
            };
            string modeFlag;
            System.Drawing.Point point;
            System.Drawing.Rectangle[] buildRects;
            var image = RegionCaptureTasks.GetRegionImage_Mo(options, out modeFlag, out point, out buildRects);
            return image as Bitmap;
        }
    }
}
