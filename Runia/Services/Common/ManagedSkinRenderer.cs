using System;
using System.Collections.Generic;

namespace Runia.Services.Common;

internal sealed class ManagedSkinRenderer
{
    private const double CameraDistance = 60;
    private const double FieldOfViewDegrees = 45;
    private const double NearPlaneDistance = 25;
    private const double FarPlaneDistance = 100;
    private const double CameraTargetY = -2;
    private const float DepthTieTolerance = 0.0000001f;
    private readonly List<Triangle> _triangles = [];
    private byte[]? _texture;
    private int _textureWidth;
    private int _textureHeight;
    private float[] _depthBuffer = [];
    private byte[] _layerBuffer = [];

    public void SetSkin(byte[] bgra, int width, int height)
    {
        if (width < 64 || width != height || width % 64 != 0)
            throw new ArgumentException("Minecraft skins must be square and have dimensions divisible by 64.", nameof(width));
        if (bgra.Length < checked(width * height * 4))
            throw new ArgumentException("The skin pixel buffer is incomplete.", nameof(bgra));

        _texture = bgra;
        _textureWidth = width;
        _textureHeight = height;
        _triangles.Clear();

        var slim = IsSlimSkin(bgra, width);
        AddPart(0, 10, 0, 8, 8, 8, 8, 8, 1, false);
        AddPart(0, 10, 0, 8, 8, 8, 40, 8, 1.12, true);
        AddPart(0, 0, 0, 8, 12, 4, 20, 20, 1, false);
        AddPart(0, 0, 0, 8, 12, 4, 20, 36, 1.06, true);

        if (height >= 64)
        {
            AddPart(-6, 0, 0, 4, 12, 4, 44, 20, 1, false, true, true);
            AddPart(-6, 0, 0, 4, 12, 4, 44, 36, 1.08, true, true, true);
            AddPart(6, 0, 0, 4, 12, 4, 36, 52, 1, false, true);
            AddPart(6, 0, 0, 4, 12, 4, 52, 52, 1.08, true, true);
            AddPart(-2, -12, 0, 4, 12, 4, 4, 20, 1, false);
            AddPart(-2, -12, 0, 4, 12, 4, 4, 36, 1.08, true);
            AddPart(2, -12, 0, 4, 12, 4, 20, 52, 1, false);
            AddPart(2, -12, 0, 4, 12, 4, 4, 52, 1.08, true);
        }

        void AddPart(double x, double y, double z, double w, double h, double d, int u, int v,
            double expansion, bool overlay, bool isArm = false, bool isLeft = false)
        {
            var actualWidth = isArm && slim ? 3 : w;
            var actualX = x + (isArm && slim ? (isLeft ? 0.5 : -0.5) : 0);
            AddBox(actualX, y, z, actualWidth, h, d, u, v, expansion, overlay ? 0.08 : 0, overlay);
        }
    }

    public void Render(byte[] pixels, int width, int height, double angleX, double angleY)
    {
        var pixelCount = checked(width * height);
        if (pixels.Length < pixelCount * 4)
            throw new ArgumentException("The output buffer is smaller than the render target.", nameof(pixels));

        Array.Clear(pixels, 0, pixelCount * 4);
        if (_texture is null || _triangles.Count == 0 || width <= 0 || height <= 0)
            return;

        EnsureBuffers(pixelCount);
        Array.Fill(_depthBuffer, float.NegativeInfinity, 0, pixelCount);
        Array.Clear(_layerBuffer, 0, pixelCount);

        var radiansX = angleX * Math.PI / 180;
        var radiansY = angleY * Math.PI / 180;
        var cosX = Math.Cos(radiansX);
        var sinX = Math.Sin(radiansX);
        var cosY = Math.Cos(radiansY);
        var sinY = Math.Sin(radiansY);
        var focalLength = height * 0.5 / Math.Tan(FieldOfViewDegrees * Math.PI / 360);

        foreach (var triangle in _triangles)
        {
            if (!TryProject(triangle.A, cosX, sinX, cosY, sinY, focalLength, width, height, out var a) ||
                !TryProject(triangle.B, cosX, sinX, cosY, sinY, focalLength, width, height, out var b) ||
                !TryProject(triangle.C, cosX, sinX, cosY, sinY, focalLength, width, height, out var c))
                continue;

            Rasterize(triangle, a, b, c, pixels, width, height);
        }
    }

    private void AddBox(double x, double y, double z, double w, double h, double d, int u, int v,
        double expansion, double surfaceOffset, bool overlay)
    {
        var hw = w / 2 * expansion + surfaceOffset;
        var hh = h / 2 * expansion + surfaceOffset;
        var hd = d / 2 * expansion + surfaceOffset;
        Point3[] p =
        [
            new(x - hw, y + hh, z + hd), new(x + hw, y + hh, z + hd),
            new(x + hw, y - hh, z + hd), new(x - hw, y - hh, z + hd),
            new(x + hw, y + hh, z - hd), new(x - hw, y + hh, z - hd),
            new(x - hw, y - hh, z - hd), new(x + hw, y - hh, z - hd)
        ];

        void Face(int a, int b, int c, int d, double u0, double v0, double faceWidth, double faceHeight, bool flip = false)
        {
            var insetX = 0.5 / _textureWidth;
            var insetY = 0.5 / _textureHeight;
            var left = u0 / 64 + insetX;
            var right = (u0 + faceWidth) / 64 - insetX;
            var top = v0 / 64 + insetY;
            var bottom = (v0 + faceHeight) / 64 - insetY;
            if (flip)
            {
                AddQuad(p[a], p[b], p[c], p[d], new(left, bottom), new(left, top), new(right, top), new(right, bottom), overlay);
            }
            else
            {
                AddQuad(p[a], p[b], p[c], p[d], new(left, top), new(right, top), new(right, bottom), new(left, bottom), overlay);
            }
        }

        Face(0, 1, 2, 3, u, v, w, h);
        Face(1, 4, 7, 2, u + w, v, d, h);
        Face(4, 5, 6, 7, u + w + d, v, w, h);
        Face(5, 0, 3, 6, u - d, v, d, h);
        Face(5, 4, 1, 0, u, v - d, w, d);
        Face(2, 7, 6, 3, u + w, v - d, w, d, true);
    }

    private void AddQuad(Point3 a, Point3 b, Point3 c, Point3 d, Point2 ta, Point2 tb, Point2 tc, Point2 td, bool overlay)
    {
        AddTriangle(new(a, ta), new(c, tc), new(b, tb), overlay);
        AddTriangle(new(a, ta), new(d, td), new(c, tc), overlay);
    }

    private void AddTriangle(Vertex a, Vertex b, Vertex c, bool overlay)
    {
        _triangles.Add(new Triangle(a, b, c, overlay, overlay || HasTransparentTexel(a, b, c)));
    }

    private bool HasTransparentTexel(Vertex a, Vertex b, Vertex c)
    {
        var minX = Math.Clamp((int)Math.Floor(Math.Min(a.Texture.X, Math.Min(b.Texture.X, c.Texture.X)) * _textureWidth), 0, _textureWidth - 1);
        var maxX = Math.Clamp((int)Math.Ceiling(Math.Max(a.Texture.X, Math.Max(b.Texture.X, c.Texture.X)) * _textureWidth) - 1, 0, _textureWidth - 1);
        var minY = Math.Clamp((int)Math.Floor(Math.Min(a.Texture.Y, Math.Min(b.Texture.Y, c.Texture.Y)) * _textureHeight), 0, _textureHeight - 1);
        var maxY = Math.Clamp((int)Math.Ceiling(Math.Max(a.Texture.Y, Math.Max(b.Texture.Y, c.Texture.Y)) * _textureHeight) - 1, 0, _textureHeight - 1);

        for (var y = minY; y <= maxY; y++)
        {
            for (var x = minX; x <= maxX; x++)
            {
                if (_texture![(y * _textureWidth + x) * 4 + 3] < 255)
                    return true;
            }
        }

        return false;
    }

    private bool IsSlimSkin(byte[] texture, int width)
    {
        var scale = width / 64;
        var markerX = 54 * scale + scale / 2;
        var markerY = 20 * scale + scale / 2;
        var marker = (markerY * width + markerX) * 4 + 3;
        return texture[marker] < 128;
    }

    private static bool TryProject(Vertex vertex, double cosX, double sinX, double cosY, double sinY,
        double focalLength, int width, int height, out ScreenVertex result)
    {
        var x = vertex.Position.X * cosY + vertex.Position.Z * sinY;
        var zAfterY = -vertex.Position.X * sinY + vertex.Position.Z * cosY;
        var y = vertex.Position.Y * cosX - zAfterY * sinX;
        var z = vertex.Position.Y * sinX + zAfterY * cosX;
        var depth = CameraDistance - z;
        if (depth <= NearPlaneDistance || depth >= FarPlaneDistance)
        {
            result = default;
            return false;
        }

        var inverseDepth = 1 / depth;
        result = new ScreenVertex(
            width * 0.5 + x * focalLength * inverseDepth,
            height * 0.5 - (y - CameraTargetY) * focalLength * inverseDepth,
            inverseDepth,
            vertex.Texture.X * inverseDepth,
            vertex.Texture.Y * inverseDepth);
        return true;
    }

    private void Rasterize(Triangle triangle, ScreenVertex a, ScreenVertex b, ScreenVertex c, byte[] output, int width, int height)
    {
        var area = Edge(a.X, a.Y, b.X, b.Y, c.X, c.Y);
        if (Math.Abs(area) < 1e-8)
            return;
        if (!triangle.HasTransparency && area >= 0)
            return;

        var minX = Math.Max(0, (int)Math.Floor(Math.Min(a.X, Math.Min(b.X, c.X))));
        var maxX = Math.Min(width - 1, (int)Math.Ceiling(Math.Max(a.X, Math.Max(b.X, c.X))) - 1);
        var minY = Math.Max(0, (int)Math.Floor(Math.Min(a.Y, Math.Min(b.Y, c.Y))));
        var maxY = Math.Min(height - 1, (int)Math.Ceiling(Math.Max(a.Y, Math.Max(b.Y, c.Y))) - 1);
        if (minX > maxX || minY > maxY)
            return;

        var inverseArea = 1 / area;
        var weightAStepX = (b.Y - c.Y) * inverseArea;
        var weightAStepY = (c.X - b.X) * inverseArea;
        var weightBStepX = (c.Y - a.Y) * inverseArea;
        var weightBStepY = (a.X - c.X) * inverseArea;
        var weightCStepX = (a.Y - b.Y) * inverseArea;
        var weightCStepY = (b.X - a.X) * inverseArea;
        var startX = minX + 0.5;
        var startY = minY + 0.5;
        var weightAStart = Edge(b.X, b.Y, c.X, c.Y, startX, startY) * inverseArea;
        var weightBStart = Edge(c.X, c.Y, a.X, a.Y, startX, startY) * inverseArea;
        var weightCStart = 1 - weightAStart - weightBStart;
        var invDepthStepX = weightAStepX * a.InverseDepth + weightBStepX * b.InverseDepth + weightCStepX * c.InverseDepth;
        var invDepthStepY = weightAStepY * a.InverseDepth + weightBStepY * b.InverseDepth + weightCStepY * c.InverseDepth;
        var uStepX = weightAStepX * a.UOverDepth + weightBStepX * b.UOverDepth + weightCStepX * c.UOverDepth;
        var uStepY = weightAStepY * a.UOverDepth + weightBStepY * b.UOverDepth + weightCStepY * c.UOverDepth;
        var vStepX = weightAStepX * a.VOverDepth + weightBStepX * b.VOverDepth + weightCStepX * c.VOverDepth;
        var vStepY = weightAStepY * a.VOverDepth + weightBStepY * b.VOverDepth + weightCStepY * c.VOverDepth;
        var invDepthRow = weightAStart * a.InverseDepth + weightBStart * b.InverseDepth + weightCStart * c.InverseDepth;
        var uRow = weightAStart * a.UOverDepth + weightBStart * b.UOverDepth + weightCStart * c.UOverDepth;
        var vRow = weightAStart * a.VOverDepth + weightBStart * b.VOverDepth + weightCStart * c.VOverDepth;

        for (var y = minY; y <= maxY; y++)
        {
            var wa = weightAStart + (y - minY) * weightAStepY;
            var wb = weightBStart + (y - minY) * weightBStepY;
            var wc = weightCStart + (y - minY) * weightCStepY;
            var inverseDepth = invDepthRow;
            var uOverDepth = uRow;
            var vOverDepth = vRow;
            for (var x = minX; x <= maxX; x++)
            {
                if (wa >= -1e-9 && wb >= -1e-9 && wc >= -1e-9 && inverseDepth > 0)
                {
                    var index = y * width + x;
                    var depth = (float)inverseDepth;
                    var layer = triangle.Overlay ? (byte)1 : (byte)0;
                    if (depth > _depthBuffer[index] + DepthTieTolerance ||
                        (Math.Abs(depth - _depthBuffer[index]) <= DepthTieTolerance && layer >= _layerBuffer[index]))
                    {
                        var reciprocalDepth = 1 / inverseDepth;
                        var textureX = Math.Clamp((int)(uOverDepth * reciprocalDepth * _textureWidth), 0, _textureWidth - 1);
                        var textureY = Math.Clamp((int)(vOverDepth * reciprocalDepth * _textureHeight), 0, _textureHeight - 1);
                        var textureIndex = (textureY * _textureWidth + textureX) * 4;
                        var alpha = _texture![textureIndex + 3];
                        if (alpha != 0)
                        {
                            BlendPixel(output, index * 4, _texture, textureIndex, alpha);
                            _depthBuffer[index] = depth;
                            _layerBuffer[index] = layer;
                        }
                    }
                }

                wa += weightAStepX;
                wb += weightBStepX;
                wc += weightCStepX;
                inverseDepth += invDepthStepX;
                uOverDepth += uStepX;
                vOverDepth += vStepX;
            }
            invDepthRow += invDepthStepY;
            uRow += uStepY;
            vRow += vStepY;
        }
    }

    private void EnsureBuffers(int count)
    {
        if (_depthBuffer.Length >= count)
            return;
        _depthBuffer = new float[count];
        _layerBuffer = new byte[count];
    }

    private static void BlendPixel(byte[] target, int targetIndex, byte[] source, int sourceIndex, byte alpha)
    {
        if (alpha == 255)
        {
            Buffer.BlockCopy(source, sourceIndex, target, targetIndex, 4);
            return;
        }

        var sourceAlpha = alpha / 255d;
        var destinationAlpha = target[targetIndex + 3] / 255d;
        var resultAlpha = sourceAlpha + destinationAlpha * (1 - sourceAlpha);
        if (resultAlpha <= 0)
            return;
        var destinationWeight = destinationAlpha * (1 - sourceAlpha);
        target[targetIndex] = ToByte((source[sourceIndex] * sourceAlpha + target[targetIndex] * destinationWeight) / resultAlpha);
        target[targetIndex + 1] = ToByte((source[sourceIndex + 1] * sourceAlpha + target[targetIndex + 1] * destinationWeight) / resultAlpha);
        target[targetIndex + 2] = ToByte((source[sourceIndex + 2] * sourceAlpha + target[targetIndex + 2] * destinationWeight) / resultAlpha);
        target[targetIndex + 3] = ToByte(resultAlpha * 255);
    }

    private static byte ToByte(double value) => (byte)Math.Clamp((int)Math.Round(value), 0, 255);
    private static double Edge(double ax, double ay, double bx, double by, double px, double py) =>
        (bx - ax) * (py - ay) - (by - ay) * (px - ax);
    private readonly record struct Point2(double X, double Y);
    private readonly record struct Point3(double X, double Y, double Z);
    private readonly record struct Vertex(Point3 Position, Point2 Texture);
    private readonly record struct ScreenVertex(double X, double Y, double InverseDepth, double UOverDepth, double VOverDepth);
    private readonly record struct Triangle(Vertex A, Vertex B, Vertex C, bool Overlay, bool HasTransparency);
}
