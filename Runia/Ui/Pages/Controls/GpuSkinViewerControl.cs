using Avalonia.OpenGL;
using Avalonia.OpenGL.Controls;
using Avalonia.Controls;
using Avalonia.Threading;
using System.IO;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Runia.Ui.Pages.Controls;

internal sealed class GpuSkinViewerControl : OpenGlControlBase
{
    private byte[] _skinPixels = [];
    private int _skinWidth;
    private int _skinHeight;
    private double _angleX;
    private double _angleY;
    private bool _skinDirty;
    private bool _meshDirty;
    private bool _isInitialized;
    private bool _hasRenderedFrame;
    private bool _enableFxaa;
    private bool _enableSsaa;
    private bool _isSlim;
    private string _lastError = "GPU-рендерер инициализируется";
    private bool _gpuUnavailable;

    private uint _texture;
    private uint _vertexBuffer;
    private uint _indexBuffer;
    private uint _indexCount;
    private uint _baseIndexCount;
    private uint _overlayIndexCount;
    private uint _shaderProgram;
    private int _angleXLocation;
    private int _angleYLocation;
    private int _aspectLocation;

    private glClearColorDelegate? _glClearColor;
    private glClearDelegate? _glClear;
    private glViewportDelegate? _glViewport;
    private glEnableDelegate? _glEnable;
    private glDisableDelegate? _glDisable;
    private glGenTexturesDelegate? _glGenTextures;
    private glBindTextureDelegate? _glBindTexture;
    private glTexParameteriDelegate? _glTexParameteri;
    private glTexImage2DDelegate? _glTexImage2D;
    private glDeleteTexturesDelegate? _glDeleteTextures;
    private glGenBuffersDelegate? _glGenBuffers;
    private glBindBufferDelegate? _glBindBuffer;
    private glBufferDataDelegate? _glBufferData;
    private glDeleteBuffersDelegate? _glDeleteBuffers;
    private glCreateShaderDelegate? _glCreateShader;
    private glShaderSourceDelegate? _glShaderSource;
    private glCompileShaderDelegate? _glCompileShader;
    private glGetShaderivDelegate? _glGetShaderiv;
    private glGetShaderInfoLogDelegate? _glGetShaderInfoLog;
    private glCreateProgramDelegate? _glCreateProgram;
    private glAttachShaderDelegate? _glAttachShader;
    private glDeleteShaderDelegate? _glDeleteShader;
    private glDeleteProgramDelegate? _glDeleteProgram;
    private glLinkProgramDelegate? _glLinkProgram;
    private glGetProgramivDelegate? _glGetProgramiv;
    private glGetUniformLocationDelegate? _glGetUniformLocation;
    private glGetAttribLocationDelegate? _glGetAttribLocation;
    private glEnableVertexAttribArrayDelegate? _glEnableVertexAttribArray;
    private glVertexAttribPointerDelegate? _glVertexAttribPointer;
    private glDrawElementsDelegate? _glDrawElements;
    private glUseProgramDelegate? _glUseProgram;
    private glUniform1fDelegate? _glUniform1f;
    private glUniform1iDelegate? _glUniform1i;
    private glActiveTextureDelegate? _glActiveTexture;
    private glBlendFuncSeparateDelegate? _glBlendFuncSeparate;
    private glDepthFuncDelegate? _glDepthFunc;
    private glGetErrorDelegate? _glGetError;

    public bool IsGpuReady => _isInitialized && _hasRenderedFrame;
    public bool HasGpuFailure => _gpuUnavailable;
    public bool IsGpuInitializing => !IsGpuReady && !_gpuUnavailable;
    public string LastError => _lastError;
    public event EventHandler? GpuReady;

    public void SetAntiAliasing(bool enableFxaa, bool enableSsaa)
    {
        _enableFxaa = enableFxaa;
        _enableSsaa = enableSsaa;
        RequestNextFrameRendering();
    }

    public void SetSkin(byte[] pixels, int width, int height)
    {
        if (width < 64 || width != height || width % 64 != 0)
            throw new ArgumentException("Minecraft skins must be square and have dimensions divisible by 64.", nameof(width));
        if (pixels.Length < checked(width * height * 4))
            throw new ArgumentException("The skin pixel buffer is incomplete.", nameof(pixels));

        _skinPixels = pixels;
        _skinWidth = width;
        _skinHeight = height;
        var scale = width / 64;
        var markerX = 54 * scale + scale / 2;
        var markerY = 20 * scale + scale / 2;
        var markerIndex = (markerY * width + markerX) * 4 + 3;
        _isSlim = markerIndex >= 0 && markerIndex < pixels.Length && pixels[markerIndex] < 128;
        _meshDirty = true;
        _skinDirty = true;
        _hasRenderedFrame = false;
        RequestNextFrameRendering();
    }

    public void SetRotation(double angleX, double angleY)
    {
        _angleX = angleX;
        _angleY = angleY;
        RequestNextFrameRendering();
    }

    public void RequestFreshFrame()
    {
        _hasRenderedFrame = false;
        Dispatcher.UIThread.Post(RequestNextFrameRendering);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        RequestNextFrameRendering();
    }

    protected override void OnOpenGlInit(GlInterface gl)
    {
        _skinDirty = _skinWidth > 0 && _skinHeight > 0;
        _meshDirty = _skinWidth > 0 && _skinHeight > 0;
        _hasRenderedFrame = false;
        uint vertexShader = 0;
        uint fragmentShader = 0;
        try
        {
            AppendGpuLog("GPU init started");
            ResolveMethods(gl);
            AppendGpuLog("OpenGL procedures resolved");
            _glEnable!(0x0BE2);
            _glEnable!(0x0B71);
            _glBlendFuncSeparate!(0x0302, 0x0303, 1, 0x0303);
            _glDepthFunc!(0x0201);

            AppendGpuLog("Compiling GPU shaders");
            vertexShader = CompileShader(gl, 0x8B31, VertexShaderSource, "vertex");
            fragmentShader = CompileShader(gl, 0x8B30, FragmentShaderSource, "fragment");
            _shaderProgram = _glCreateProgram!();
            _glAttachShader!(_shaderProgram, vertexShader);
            _glAttachShader!(_shaderProgram, fragmentShader);
            _glLinkProgram!(_shaderProgram);
            _glGetProgramiv!(_shaderProgram, 0x8B82, out var linkStatus);
            if (linkStatus == 0)
                throw new InvalidOperationException("OpenGL shader program linking failed.");
            _glDeleteShader!(vertexShader);
            vertexShader = 0;
            _glDeleteShader!(fragmentShader);
            fragmentShader = 0;
            AppendGpuLog("GPU shaders linked");

            _angleXLocation = _glGetUniformLocation!(_shaderProgram, "angleX");
            _angleYLocation = _glGetUniformLocation!(_shaderProgram, "angleY");
            _aspectLocation = _glGetUniformLocation!(_shaderProgram, "aspect");
            var textureLocation = _glGetUniformLocation!(_shaderProgram, "skinTexture");

            var positionLocation = _glGetAttribLocation!(_shaderProgram, "position");
            var textureCoordinateLocation = _glGetAttribLocation!(_shaderProgram, "textureCoordinate");

            BuildMesh(_isSlim, _skinWidth, _skinHeight, out var vertices, out var indices, out var baseIndexCount, out var overlayIndexCount);
            _baseIndexCount = baseIndexCount;
            _overlayIndexCount = overlayIndexCount;
            var bufferArray = new uint[2];
            var bufferHandle = GCHandle.Alloc(bufferArray, GCHandleType.Pinned);
            try
            {
                _glGenBuffers!(2, bufferHandle.AddrOfPinnedObject());
            }
            finally
            {
                bufferHandle.Free();
            }
            _vertexBuffer = bufferArray[0];
            _indexBuffer = bufferArray[1];

            var vertexHandle = GCHandle.Alloc(vertices, GCHandleType.Pinned);
            try
            {
                _glBindBuffer!(0x8892, _vertexBuffer);
                _glBufferData!(0x8892, (nuint)(vertices.Length * sizeof(float)), vertexHandle.AddrOfPinnedObject(), 0x88E4);
            }
            finally
            {
                vertexHandle.Free();
            }

            var indexHandle = GCHandle.Alloc(indices, GCHandleType.Pinned);
            try
            {
                _glBindBuffer!(0x8893, _indexBuffer);
                _glBufferData!(0x8893, (nuint)(indices.Length * sizeof(uint)), indexHandle.AddrOfPinnedObject(), 0x88E4);
            }
            finally
            {
                indexHandle.Free();
            }
            _indexCount = (uint)indices.Length;

            _glUseProgram!(_shaderProgram);
            _glEnableVertexAttribArray!((uint)positionLocation);
            _glBindBuffer!(0x8892, _vertexBuffer);
            _glVertexAttribPointer!((uint)positionLocation, 3, 0x1406, 0, 20, IntPtr.Zero);
            _glEnableVertexAttribArray!((uint)textureCoordinateLocation);
            _glVertexAttribPointer!((uint)textureCoordinateLocation, 2, 0x1406, 0, 20, new IntPtr(12));

            var textureArray = new uint[1];
            var textureHandle = GCHandle.Alloc(textureArray, GCHandleType.Pinned);
            try
            {
                _glGenTextures!(1, textureHandle.AddrOfPinnedObject());
            }
            finally
            {
                textureHandle.Free();
            }
            _texture = textureArray[0];
            _glActiveTexture!(0x84C0);
            _glBindTexture!(0x0DE1, _texture);
            _glUniform1i!(textureLocation, 0);

            if (_meshDirty)
                RebuildMesh(gl);
            if (_skinDirty)
                UploadSkin();
            var glError = _glGetError?.Invoke() ?? 0;
            if (glError != 0)
                throw new InvalidOperationException($"OpenGL context initialization failed (0x{glError:X}).");
            _meshDirty = false;
            _isInitialized = true;
            _lastError = string.Empty;
            AppendGpuLog("GPU init completed");
            RequestNextFrameRendering();
        }
        catch (Exception exception)
        {
            if (vertexShader != 0)
                _glDeleteShader?.Invoke(vertexShader);
            if (fragmentShader != 0)
                _glDeleteShader?.Invoke(fragmentShader);
            ReleaseGpuResources();
            _isInitialized = false;
            _hasRenderedFrame = false;
            _gpuUnavailable = true;
            _lastError = exception.Message;
            AppendGpuLog($"GPU init failed: {exception}");
        }
    }

    protected override void OnOpenGlDeinit(GlInterface gl)
    {
        ReleaseGpuResources();
        _isInitialized = false;
        _hasRenderedFrame = false;
        _gpuUnavailable = false;
        _skinDirty = _skinWidth > 0 && _skinHeight > 0;
        _meshDirty = _skinWidth > 0 && _skinHeight > 0;
        _lastError = "OpenGL-контекст пересоздаётся";
    }

    protected override void OnOpenGlRender(GlInterface gl, int framebuffer)
    {
        if (!_isInitialized || _skinWidth <= 0 || _skinHeight <= 0 || Bounds.Width <= 0 || Bounds.Height <= 0)
            return;

        if (_skinDirty)
            UploadSkin();
        if (_meshDirty)
            RebuildMesh(gl);

        var boundsWidth = Math.Max(1, Bounds.Width);
        var boundsHeight = Math.Max(1, Bounds.Height);
        var renderWidth = Math.Max(1, (int)Math.Ceiling(Math.Min(320, boundsWidth)));
        var renderHeight = Math.Max(1, (int)Math.Ceiling(Math.Min(400, boundsHeight)));
        var imageScale = Math.Min(boundsWidth / renderWidth, boundsHeight / renderHeight);
        var renderScaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        var viewportWidth = Math.Max(1, (int)Math.Round(renderWidth * imageScale * renderScaling));
        var viewportHeight = Math.Max(1, (int)Math.Round(renderHeight * imageScale * renderScaling));
        var viewportX = Math.Max(0, (int)Math.Round((boundsWidth - renderWidth * imageScale) * renderScaling / 2));
        var viewportY = Math.Max(0, (int)Math.Round((boundsHeight - renderHeight * imageScale) * renderScaling / 2));
        _glViewport!(viewportX, viewportY, viewportWidth, viewportHeight);
        _glClearColor!(0, 0, 0, 0);
        _glClear!(0x00004100 | 0x00000100);
        _glUseProgram!(_shaderProgram);
        _glUniform1f!(_angleXLocation, (float)_angleX);
        _glUniform1f!(_angleYLocation, (float)_angleY);
        _glUniform1f!(_aspectLocation, (float)viewportWidth / viewportHeight);

        _glActiveTexture!(0x84C0);
        _glBindTexture!(0x0DE1, _texture);
        _glBindBuffer!(0x8893, _indexBuffer);
        if (_baseIndexCount > 0)
            _glDrawElements!(0x0004, _baseIndexCount, 0x1405, IntPtr.Zero);
        if (_overlayIndexCount > 0)
            _glDrawElements!(0x0004, _overlayIndexCount, 0x1405, new IntPtr((int)_baseIndexCount * 4));
        if (!_hasRenderedFrame)
        {
            _hasRenderedFrame = true;
            GpuReady?.Invoke(this, EventArgs.Empty);
        }
    }

    private void ReleaseGpuResources()
    {
        if (_texture != 0)
        {
            _glDeleteTextures?.Invoke(1, in _texture);
            _texture = 0;
        }
        if (_vertexBuffer != 0)
        {
            _glDeleteBuffers?.Invoke(1, in _vertexBuffer);
            _vertexBuffer = 0;
        }
        if (_indexBuffer != 0)
        {
            _glDeleteBuffers?.Invoke(1, in _indexBuffer);
            _indexBuffer = 0;
        }
        if (_shaderProgram != 0)
        {
            _glDeleteProgram?.Invoke(_shaderProgram);
            _shaderProgram = 0;
        }
    }

    private void RebuildMesh(GlInterface gl)
    {
        BuildMesh(_isSlim, _skinWidth, _skinHeight, out var vertices, out var indices, out var baseIndexCount, out var overlayIndexCount);
        _baseIndexCount = baseIndexCount;
        _overlayIndexCount = overlayIndexCount;

        var vertexHandle = GCHandle.Alloc(vertices, GCHandleType.Pinned);
        try
        {
            _glBindBuffer!(0x8892, _vertexBuffer);
            _glBufferData!(0x8892, (nuint)(vertices.Length * sizeof(float)), vertexHandle.AddrOfPinnedObject(), 0x88E4);
        }
        finally
        {
            vertexHandle.Free();
        }

        var indexHandle = GCHandle.Alloc(indices, GCHandleType.Pinned);
        try
        {
            _glBindBuffer!(0x8893, _indexBuffer);
            _glBufferData!(0x8893, (nuint)(indices.Length * sizeof(uint)), indexHandle.AddrOfPinnedObject(), 0x88E4);
        }
        finally
        {
            indexHandle.Free();
        }

        _indexCount = (uint)indices.Length;
        _meshDirty = false;
    }

    private void UploadSkin()
    {
        if (_skinWidth == 0 || _skinHeight == 0)
            return;

        _glBindTexture!(0x0DE1, _texture);
        _glTexParameteri!(0x0DE1, 0x2801, 0x2600);
        _glTexParameteri!(0x0DE1, 0x2800, 0x2600);
        _glTexParameteri!(0x0DE1, 0x2802, 0x812F);
        _glTexParameteri!(0x0DE1, 0x2803, 0x812F);

        var rgbaPixels = new byte[_skinPixels.Length];
        var rowBytes = _skinWidth * 4;
        for (var y = 0; y < _skinHeight; y++)
        {
            var row = y * rowBytes;
            for (var x = 0; x < rowBytes; x += 4)
            {
                rgbaPixels[row + x] = _skinPixels[row + x + 2];
                rgbaPixels[row + x + 1] = _skinPixels[row + x + 1];
                rgbaPixels[row + x + 2] = _skinPixels[row + x];
                rgbaPixels[row + x + 3] = _skinPixels[row + x + 3];
            }
        }
        var rgbaHandle = GCHandle.Alloc(rgbaPixels, GCHandleType.Pinned);
        try
        {
            _glTexImage2D!(0x0DE1, 0, 0x1908, _skinWidth, _skinHeight, 0, 0x1908, 0x1401, rgbaHandle.AddrOfPinnedObject());
            var glError = _glGetError?.Invoke() ?? 0;
            if (glError != 0)
                throw new InvalidOperationException($"OpenGL skin texture upload failed (0x{glError:X}).");
        }
        finally
        {
            rgbaHandle.Free();
        }
        _skinDirty = false;
    }

    private uint CompileShader(GlInterface gl, uint type, string source, string stage)
    {
        var shader = _glCreateShader!(type);
        IntPtr sourcePointer = Marshal.StringToHGlobalAnsi(source);
        try
        {
            var sourcePointers = new IntPtr[1];
            sourcePointers[0] = sourcePointer;
            var pointerHandle = GCHandle.Alloc(sourcePointers, GCHandleType.Pinned);
            try
            {
                _glShaderSource!(shader, 1, pointerHandle.AddrOfPinnedObject(), IntPtr.Zero);
            }
            finally
            {
                pointerHandle.Free();
            }
        }
        finally
        {
            Marshal.FreeHGlobal(sourcePointer);
        }

        _glCompileShader!(shader);
        _glGetShaderiv!(shader, 0x8B81, out var compileStatus);
        if (compileStatus == 0)
        {
            var log = new byte[4096];
            var logHandle = GCHandle.Alloc(log, GCHandleType.Pinned);
            try
            {
                _glGetShaderInfoLog!(shader, log.Length, out var logLength, logHandle.AddrOfPinnedObject());
                var message = System.Text.Encoding.UTF8.GetString(log, 0, Math.Max(0, logLength));
                throw new InvalidOperationException($"OpenGL {stage} shader compilation failed: {message.Trim()}");
            }
            finally
            {
                logHandle.Free();
            }
        }
        return shader;
    }

    private void ResolveMethods(GlInterface gl)
    {
        _glClearColor = GetDelegate<glClearColorDelegate>(gl, "glClearColor");
        _glClear = GetDelegate<glClearDelegate>(gl, "glClear");
        _glViewport = GetDelegate<glViewportDelegate>(gl, "glViewport");
        _glEnable = GetDelegate<glEnableDelegate>(gl, "glEnable");
        _glDisable = GetDelegate<glDisableDelegate>(gl, "glDisable");
        _glGenTextures = GetDelegate<glGenTexturesDelegate>(gl, "glGenTextures");
        _glBindTexture = GetDelegate<glBindTextureDelegate>(gl, "glBindTexture");
        _glTexParameteri = GetDelegate<glTexParameteriDelegate>(gl, "glTexParameteri");
        _glTexImage2D = GetDelegate<glTexImage2DDelegate>(gl, "glTexImage2D");
        _glDeleteTextures = GetDelegate<glDeleteTexturesDelegate>(gl, "glDeleteTextures");
        _glGenBuffers = GetDelegate<glGenBuffersDelegate>(gl, "glGenBuffers");
        _glBindBuffer = GetDelegate<glBindBufferDelegate>(gl, "glBindBuffer");
        _glBufferData = GetDelegate<glBufferDataDelegate>(gl, "glBufferData");
        _glDeleteBuffers = GetDelegate<glDeleteBuffersDelegate>(gl, "glDeleteBuffers");
        _glCreateShader = GetDelegate<glCreateShaderDelegate>(gl, "glCreateShader");
        _glShaderSource = GetDelegate<glShaderSourceDelegate>(gl, "glShaderSource");
        _glCompileShader = GetDelegate<glCompileShaderDelegate>(gl, "glCompileShader");
        _glGetShaderiv = GetDelegate<glGetShaderivDelegate>(gl, "glGetShaderiv");
        _glGetShaderInfoLog = GetDelegate<glGetShaderInfoLogDelegate>(gl, "glGetShaderInfoLog");
        _glCreateProgram = GetDelegate<glCreateProgramDelegate>(gl, "glCreateProgram");
        _glAttachShader = GetDelegate<glAttachShaderDelegate>(gl, "glAttachShader");
        _glDeleteShader = GetDelegate<glDeleteShaderDelegate>(gl, "glDeleteShader");
        _glDeleteProgram = GetDelegate<glDeleteProgramDelegate>(gl, "glDeleteProgram");
        _glLinkProgram = GetDelegate<glLinkProgramDelegate>(gl, "glLinkProgram");
        _glGetProgramiv = GetDelegate<glGetProgramivDelegate>(gl, "glGetProgramiv");
        _glGetUniformLocation = GetDelegate<glGetUniformLocationDelegate>(gl, "glGetUniformLocation");
        _glGetAttribLocation = GetDelegate<glGetAttribLocationDelegate>(gl, "glGetAttribLocation");
        _glEnableVertexAttribArray = GetDelegate<glEnableVertexAttribArrayDelegate>(gl, "glEnableVertexAttribArray");
        _glVertexAttribPointer = GetDelegate<glVertexAttribPointerDelegate>(gl, "glVertexAttribPointer");
        _glDrawElements = GetDelegate<glDrawElementsDelegate>(gl, "glDrawElements");
        _glUseProgram = GetDelegate<glUseProgramDelegate>(gl, "glUseProgram");
        _glUniform1f = GetDelegate<glUniform1fDelegate>(gl, "glUniform1f");
        _glUniform1i = GetDelegate<glUniform1iDelegate>(gl, "glUniform1i");
        _glActiveTexture = GetDelegate<glActiveTextureDelegate>(gl, "glActiveTexture");
        _glBlendFuncSeparate = GetDelegate<glBlendFuncSeparateDelegate>(gl, "glBlendFuncSeparate");
        _glDepthFunc = GetDelegate<glDepthFuncDelegate>(gl, "glDepthFunc");
        _glGetError = GetDelegate<glGetErrorDelegate>(gl, "glGetError");
    }

    private static T GetDelegate<T>(GlInterface gl, string name)
    {
        var address = gl.GetProcAddress(name);
        if (address == IntPtr.Zero)
            throw new InvalidOperationException($"OpenGL procedure '{name}' is unavailable.");
        return Marshal.GetDelegateForFunctionPointer<T>(address);
    }

    private static void BuildMesh(bool isSlim, int textureWidth, int textureHeight, out float[] vertices, out uint[] indices, out uint baseIndexCount, out uint overlayIndexCount)
    {
        var positions = new List<float>();
        var baseIndices = new List<uint>();
        var overlayIndices = new List<uint>();

        void AddVertex(float[] p, int index, double u, double v)
        {
            var offset = index * 3;
            positions.Add(p[offset]); positions.Add(p[offset + 1]); positions.Add(p[offset + 2]);
            positions.Add((float)u); positions.Add((float)v);
        }

        void AddPart(double x, double y, double z, double w, double h, double d, int u, int v, double inflation, bool isOverlay, bool isArm = false, bool isLeft = false)
        {
            var actualWidth = isArm && isSlim ? 3 : w;
            var renderX = x + (isArm && isSlim ? (isLeft ? 0.5 : -0.5) : 0);
            AddBox(renderX, y, z, actualWidth, h, d, u, v, inflation, isOverlay ? 0.08 : 0, isOverlay);
        }

        void AddBox(double x, double y, double z, double w, double h, double d, int u, int v, double inflation, double surfaceOffset, bool isOverlay)
        {
            var hw = w / 2 * inflation + surfaceOffset;
            var hh = h / 2 * inflation + surfaceOffset;
            var hd = d / 2 * inflation + surfaceOffset;
            float[] p =
            [
                (float)(x-hw),(float)(y+hh),(float)(z+hd), (float)(x+hw),(float)(y+hh),(float)(z+hd),
                (float)(x+hw),(float)(y-hh),(float)(z+hd), (float)(x-hw),(float)(y-hh),(float)(z+hd),
                (float)(x+hw),(float)(y+hh),(float)(z-hd), (float)(x-hw),(float)(y+hh),(float)(z-hd),
                (float)(x-hw),(float)(y-hh),(float)(z-hd), (float)(x+hw),(float)(y-hh),(float)(z-hd)
            ];

            void Face(int a, int b, int c, int d, double u0, double v0, double fw, double fh, bool flipUv = false)
            {
                var baseIndex = (uint)(positions.Count / 5);
                var scaleX = textureWidth / 64.0;
                var scaleY = textureHeight / 64.0;
                var u1 = (u0 * scaleX + 0.5) / textureWidth;
                var v1 = (v0 * scaleY + 0.5) / textureHeight;
                var u2 = ((u0 + fw) * scaleX - 0.5) / textureWidth;
                var v2 = ((v0 + fh) * scaleY - 0.5) / textureHeight;

                if (flipUv)
                {
                    AddVertex(p, a, u1, v2); AddVertex(p, b, u1, v1); AddVertex(p, c, u2, v1); AddVertex(p, d, u2, v2);
                }
                else
                {
                    AddVertex(p, a, u1, v1); AddVertex(p, b, u2, v1); AddVertex(p, c, u2, v2); AddVertex(p, d, u1, v2);
                }

                var target = isOverlay ? overlayIndices : baseIndices;
                target.Add(baseIndex); target.Add(baseIndex + 1); target.Add(baseIndex + 2);
                target.Add(baseIndex); target.Add(baseIndex + 2); target.Add(baseIndex + 3);
            }

            Face(0,1,2,3,u,v,w,h);
            Face(1,4,7,2,u+w,v,d,h);
            Face(4,5,6,7,u+w+d,v,w,h);
            Face(5,0,3,6,u-d,v,d,h);
            Face(5,4,1,0,u,v-d,w,d);
            Face(2,7,6,3,u+w,v-d,w,d,true);
        }

        AddPart(0, 10, 0, 8, 8, 8, 8, 8, 1, false);
        AddPart(0, 10, 0, 8, 8, 8, 40, 8, 1.12, true);
        AddPart(0, 0, 0, 8, 12, 4, 20, 20, 1, false);
        AddPart(0, 0, 0, 8, 12, 4, 20, 36, 1.06, true);
        AddPart(-6, 0, 0, 4, 12, 4, 44, 20, 1, false, true, true);
        AddPart(-6, 0, 0, 4, 12, 4, 44, 36, 1.08, true, true, true);
        AddPart(6, 0, 0, 4, 12, 4, 36, 52, 1, false, true);
        AddPart(6, 0, 0, 4, 12, 4, 52, 52, 1.08, true, true);
        AddPart(-2, -12, 0, 4, 12, 4, 4, 20, 1, false);
        AddPart(-2, -12, 0, 4, 12, 4, 4, 36, 1.08, true);
        AddPart(2, -12, 0, 4, 12, 4, 20, 52, 1, false);
        AddPart(2, -12, 0, 4, 12, 4, 4, 52, 1.08, true);

        vertices = [.. positions]       ;
        baseIndexCount = (uint)baseIndices.Count;
        overlayIndexCount = (uint)overlayIndices.Count;
        indices = [.. baseIndices, .. overlayIndices];
    }

    private const string VertexShaderSource = @"
        precision mediump float;
        attribute vec3 position;
        attribute vec2 textureCoordinate;
        uniform float angleX;
        uniform float angleY;
        uniform float aspect;
        varying vec2 uv;
        void main() {
            float cx = cos(radians(angleX));
            float sx = sin(radians(angleX));
            float cy = cos(radians(angleY));
            float sy = sin(radians(angleY));
            vec3 p = position;
            float x = p.x * cy + p.z * sy;
            float zAfterY = -p.x * sy + p.z * cy;
            float y = p.y * cx - zAfterY * sx;
            float z = p.y * sx + zAfterY * cx;
            float depth = 60.0 - z;
            float focal = 1.0 / tan(radians(22.5));
            float nearPlane = 25.0;
            float farPlane = 100.0;
            float clipZ = ((farPlane + nearPlane) / (farPlane - nearPlane)) * depth
                - (2.0 * farPlane * nearPlane) / (farPlane - nearPlane);
            gl_Position = vec4(x * focal / aspect, (y + 2.0) * focal, clipZ, depth);
            uv = textureCoordinate;
        }
    ";

    private const string FragmentShaderSource = @"
        precision mediump float;
        varying vec2 uv;
        uniform sampler2D skinTexture;
        void main() {
            gl_FragColor = texture2D(skinTexture, uv);
            if (gl_FragColor.a == 0.0) discard;
        }
    ";

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void glClearColorDelegate(float r, float g, float b, float a);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void glClearDelegate(uint mask);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void glViewportDelegate(int x, int y, int width, int height);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void glEnableDelegate(uint cap);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void glDisableDelegate(uint cap);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void glGenTexturesDelegate(int count, nint textures);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void glGenTexturesManyDelegate(int count, out uint[] textures);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void glBindTextureDelegate(uint target, uint texture);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void glTexParameteriDelegate(uint target, uint name, int value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void glTexImage2DDelegate(uint target, int level, int internalFormat, int width, int height, int border, uint format, uint type, IntPtr pixels);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void glDeleteTexturesDelegate(int count, in uint texture);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void glGenBuffersDelegate(int count, nint buffers);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void glBindBufferDelegate(uint target, uint buffer);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void glBufferDataDelegate(uint target, nuint size, nint data, uint usage);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void glDeleteBuffersDelegate(int count, in uint buffer);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate uint glCreateShaderDelegate(uint type);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void glShaderSourceDelegate(uint shader, int count, nint strings, nint lengths);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void glCompileShaderDelegate(uint shader);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void glGetShaderivDelegate(uint shader, uint name, out int value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void glGetShaderInfoLogDelegate(uint shader, int maxLength, out int length, IntPtr log);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate uint glCreateProgramDelegate();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void glAttachShaderDelegate(uint program, uint shader);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void glDeleteShaderDelegate(uint shader);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void glDeleteProgramDelegate(uint program);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void glLinkProgramDelegate(uint program);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void glGetProgramivDelegate(uint program, uint name, out int value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int glGetUniformLocationDelegate(uint program, [MarshalAs(UnmanagedType.LPStr)] string name);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int glGetAttribLocationDelegate(uint program, [MarshalAs(UnmanagedType.LPStr)] string name);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void glEnableVertexAttribArrayDelegate(uint location);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void glVertexAttribPointerDelegate(uint location, int size, uint type, int normalized, int stride, IntPtr pointer);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void glDrawElementsDelegate(uint mode, uint count, uint type, IntPtr indices);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void glUseProgramDelegate(uint program);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void glUniform1fDelegate(int location, float value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void glUniform1iDelegate(int location, int value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void glActiveTextureDelegate(uint texture);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void glBlendFuncSeparateDelegate(uint sourceRgb, uint destinationRgb, uint sourceAlpha, uint destinationAlpha);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void glDepthFuncDelegate(uint function);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate uint glGetErrorDelegate();

    private static void AppendGpuLog(string message)
    {
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "log.txt");
            File.AppendAllText(path, $"{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss.fff} Information Runia.GpuSkinViewer {message}{Environment.NewLine}");
        }
        catch
        {
        }
    }
}
