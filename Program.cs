using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using OpenTK.Mathematics;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.Desktop;
using OpenTK.Graphics.OpenGL4;

class Program
{
    static void Main()
    {
        var native = new NativeWindowSettings()
        {
            Size = new Vector2i(1100, 560),
            Title = "Masina de sloturi - Trage!",
        };

        using var game = new SlotGame(GameWindowSettings.Default, native);
        game.Run();
    }
}

class SlotGame : GameWindow
{
    const int SymbolCount = 4;
    int[] symbolTextures = new int[SymbolCount];
    int shaderProgram;
    int vao;
    int vbo;
    int windowWidth = 1100;
    int windowHeight = 560;
    int[] reelIndices = new int[3];
    bool spinning = false;
    double spinStartTime;
    double spinDuration = 1.2;
    Random rnd = new Random();
    string resultText = "";
    double lastSymbolChange = 0.0;
    int pendingSpins = 0;
    int lastStartX = 60;
    int reelW = 260;
    int reelH = 300;
    int margin = 30;
    int reelStartY = 50;
    RectangleF buttonRect;
    int buttonWidth = 180;
    int buttonHeight = 80;
    int buttonGap = 20;
    readonly string[] symbolFileNames = new string[]
    {
        "seven.jpg",
        "ten.jpg",
        "cherries.jpg",
        "jackpot.jpg"
    };

    public SlotGame(GameWindowSettings gw, NativeWindowSettings nw) : base(gw, nw)
    {
        Size = new Vector2i(windowWidth, windowHeight);
        VSync = VSyncMode.On;
    }

    protected override void OnLoad()
    {
        base.OnLoad();
        GL.ClearColor(Color4.White);
        GL.Enable(EnableCap.Blend);
        GL.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        shaderProgram = CreateSimpleShader();
        float[] vertices = {
            0f, 0f, 0f, 0f,
            1f, 0f, 1f, 0f,
            1f, 1f, 1f, 1f,
            0f, 1f, 0f, 1f
        };
        vao = GL.GenVertexArray();
        vbo = GL.GenBuffer();
        GL.BindVertexArray(vao);
        GL.BindBuffer(BufferTarget.ArrayBuffer, vbo);
        GL.BufferData(BufferTarget.ArrayBuffer, vertices.Length * sizeof(float), vertices, BufferUsageHint.StaticDraw);
        int stride = 4 * sizeof(float);
        GL.EnableVertexAttribArray(0);
        GL.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, stride, 0);
        GL.EnableVertexAttribArray(1);
        GL.VertexAttribPointer(1, 2, VertexAttribPointerType.Float, false, stride, 2 * sizeof(float));
        GL.BindBuffer(BufferTarget.ArrayBuffer, 0);
        GL.BindVertexArray(0);

        for (int i = 0; i < SymbolCount; i++)
        {
            string found = FindAssetFile(symbolFileNames[i]);
            if (found != null)
            {
                try
                {
                    using var bmp = new Bitmap(found);
                    symbolTextures[i] = CreateTextureFromBitmap(bmp);
                    Console.WriteLine($"Loaded asset [{i}] = {found}");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Failed to load asset [{i}] {found}: {ex.Message}");
                    using var bmp = CreateSymbolFallbackBitmap(i + 1, reelW, reelW);
                    symbolTextures[i] = CreateTextureFromBitmap(bmp);
                    Console.WriteLine($"Using fallback for [{i}]");
                }
            }
            else
            {
                string attempted = Path.Combine(AppContext.BaseDirectory, "Assets", symbolFileNames[i]);
                Console.WriteLine($"Asset not found: {attempted}");
                using var bmp = CreateSymbolFallbackBitmap(i + 1, reelW, reelW);
                symbolTextures[i] = CreateTextureFromBitmap(bmp);
                Console.WriteLine($"Using fallback for [{i}]");
            }
        }

        for (int i = 0; i < 3; i++) reelIndices[i] = rnd.Next(SymbolCount);
        UpdateLayout();
        Console.WriteLine($"Assets search base: {AppContext.BaseDirectory}");
    }

    protected override void OnResize(ResizeEventArgs e)
    {
        base.OnResize(e);
        UpdateLayout();
    }

    void UpdateLayout()
    {
        int totalWidth = 3 * reelW + 2 * margin;
        lastStartX = (Size.X - totalWidth) / 2;
        int middleSlotX = lastStartX + (reelW + margin) * 1;
        int middleCenter = middleSlotX + reelW / 2;
        int bx = middleCenter - (buttonWidth / 2);
        int by = reelStartY + reelH + buttonGap;
        buttonRect = new RectangleF(bx, by, buttonWidth, buttonHeight);
    }

    protected override void OnUnload()
    {
        GL.DeleteProgram(shaderProgram);
        GL.DeleteBuffer(vbo);
        GL.DeleteVertexArray(vao);
        foreach (var t in symbolTextures) GL.DeleteTexture(t);
        if (whiteTexture != 0) GL.DeleteTexture(whiteTexture);
        base.OnUnload();
    }

    protected override void OnUpdateFrame(FrameEventArgs args)
    {
        base.OnUpdateFrame(args);
        var time = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        if (spinning)
        {
            if (time - lastSymbolChange > 0.06)
            {
                for (int i = 0; i < 3; i++) reelIndices[i] = (reelIndices[i] + 1) % SymbolCount;
                lastSymbolChange = time;
            }
            if (time - spinStartTime >= spinDuration)
            {
                for (int i = 0; i < 3; i++) reelIndices[i] = rnd.Next(SymbolCount);
                spinning = false;
                if (reelIndices[0] == reelIndices[1] && reelIndices[1] == reelIndices[2])
                {
                    if (reelIndices[0] == SymbolIndexByName("Jackpot"))
                        resultText = "JACKPOT! Ai castigat MARE!";
                    else
                        resultText = "Ai castigat!";
                }
                else
                {
                    resultText = "Ai pierdut.";
                }
                if (pendingSpins > 0)
                {
                    pendingSpins--;
                    StartSpin();
                }
            }
        }
    }

    protected override void OnRenderFrame(FrameEventArgs args)
    {
        base.OnRenderFrame(args);
        GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
        UpdateLayout();
        GL.Viewport(0, 0, Size.X, Size.Y);
        Matrix4 proj = Matrix4.CreateOrthographicOffCenter(0, Size.X, Size.Y, 0, -1, 1);
        GL.UseProgram(shaderProgram);
        int loc = GL.GetUniformLocation(shaderProgram, "uProjection");
        GL.UniformMatrix4(loc, false, ref proj);
        for (int i = 0; i < 3; i++)
        {
            int x = lastStartX + i * (reelW + margin);
            DrawTexturedQuad(symbolTextures[reelIndices[i]], x, reelStartY, reelW, reelH);
            DrawRectOutline(x - 4, reelStartY - 4, reelW + 8, reelH + 8, Color4.Black, 6f);
        }
        DrawTextBox((int)buttonRect.X, (int)buttonRect.Y, (int)buttonRect.Width, (int)buttonRect.Height, spinning ? Color4.DarkGreen : Color4.Green);
        DrawStringToScreen("TRAGE!", (int)buttonRect.X + 18, (int)buttonRect.Y + 24, Color4.White);
        int resultX = (Size.X / 2) - 100;
        DrawStringToScreen(resultText, resultX, reelStartY + reelH + buttonGap + buttonHeight + 12, new Color4(0f, 0f, 0f, 1f));
        SwapBuffers();
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        UpdateLayout();
        var mp = MousePosition;
        float mx = (float)mp.X;
        float my = (float)mp.Y;
        if (buttonRect.Contains(mx, my))
        {
            if (spinning)
            {
                pendingSpins++;
                resultText = "Spin queued";
            }
            else
            {
                StartSpin();
            }
        }
    }

    protected override void OnKeyDown(KeyboardKeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == OpenTK.Windowing.GraphicsLibraryFramework.Keys.Space)
        {
            if (spinning)
            {
                pendingSpins++;
                resultText = "Spin queued";
            }
            else
            {
                StartSpin();
            }
        }
    }

    void StartSpin()
    {
        spinning = true;
        spinStartTime = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        resultText = "";
        lastSymbolChange = spinStartTime;
    }

    void DrawTexturedQuad(int texture, int x, int y, int w, int h)
    {
        GL.BindVertexArray(vao);
        GL.ActiveTexture(TextureUnit.Texture0);
        GL.BindTexture(TextureTarget.Texture2D, texture);
        int locTex = GL.GetUniformLocation(shaderProgram, "uTexture");
        GL.Uniform1(locTex, 0);
        int locColor = GL.GetUniformLocation(shaderProgram, "uColor");
        GL.Uniform4(locColor, new Vector4(1f, 1f, 1f, 1f));
        Matrix4 model = Matrix4.CreateScale(w, h, 1) * Matrix4.CreateTranslation(x, y, 0);
        int locModel = GL.GetUniformLocation(shaderProgram, "uModel");
        GL.UniformMatrix4(locModel, false, ref model);
        GL.DrawArrays(PrimitiveType.TriangleFan, 0, 4);
        GL.BindVertexArray(0);
    }

    void DrawRectOutline(int x, int y, int w, int h, Color4 col, float thickness)
    {
        DrawFilledRect(x, y, w, (int)thickness, col);
        DrawFilledRect(x, y + h - (int)thickness, w, (int)thickness, col);
        DrawFilledRect(x, y + (int)thickness, (int)thickness, h - 2 * (int)thickness, col);
        DrawFilledRect(x + w - (int)thickness, y + (int)thickness, (int)thickness, h - 2 * (int)thickness, col);
    }

    void DrawFilledRect(int x, int y, int w, int h, Color4 col)
    {
        int whiteTex = EnsureWhiteTexture();
        GL.BindVertexArray(vao);
        GL.ActiveTexture(TextureUnit.Texture0);
        GL.BindTexture(TextureTarget.Texture2D, whiteTex);
        int locTex = GL.GetUniformLocation(shaderProgram, "uTexture");
        GL.Uniform1(locTex, 0);
        Matrix4 model = Matrix4.CreateScale(w, h, 1) * Matrix4.CreateTranslation(x, y, 0);
        int locModel = GL.GetUniformLocation(shaderProgram, "uModel");
        GL.UniformMatrix4(locModel, false, ref model);
        int locColor = GL.GetUniformLocation(shaderProgram, "uColor");
        GL.Uniform4(locColor, new Vector4(col.R, col.G, col.B, col.A));
        GL.DrawArrays(PrimitiveType.TriangleFan, 0, 4);
        GL.BindVertexArray(0);
    }

    void DrawTextBox(int x, int y, int w, int h, Color4 bg)
    {
        DrawFilledRect(x, y, w, h, bg);
        DrawRectOutline(x, y, w, h, Color4.Black, 2f);
    }

    int whiteTexture = 0;
    int EnsureWhiteTexture()
    {
        if (whiteTexture != 0) return whiteTexture;
        using var bmp = new Bitmap(1, 1, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.Clear(System.Drawing.Color.White);
        whiteTexture = CreateTextureFromBitmap(bmp);
        return whiteTexture;
    }

    void DrawStringToScreen(string text, int x, int y, Color4? color = null)
    {
        var col = color ?? Color4.Black;
        using var bmp = new Bitmap(1, 1);
        using var g = Graphics.FromImage(bmp);
        var font = new Font(FontFamily.GenericSansSerif, 18, System.Drawing.FontStyle.Bold);
        var size = g.MeasureString(text, font);
        using var bmp2 = new Bitmap(Math.Max(1, (int)size.Width + 4), Math.Max(1, (int)size.Height + 4), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g2 = Graphics.FromImage(bmp2);
        g2.Clear(System.Drawing.Color.Transparent);
        using var brush = new SolidBrush(System.Drawing.Color.FromArgb((int)(col.A * 255), (int)(col.R * 255), (int)(col.G * 255), (int)(col.B * 255)));
        g2.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
        g2.DrawString(text, font, brush, 0, 0);
        int tex = CreateTextureFromBitmap(bmp2);
        DrawTexturedQuad(tex, x, y, bmp2.Width, bmp2.Height);
        GL.DeleteTexture(tex);
    }

    static Bitmap CreateSymbolFallbackBitmap(int id, int w, int h)
    {
        var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.Clear(System.Drawing.Color.Transparent);
        Color bg = id switch
        {
            1 => Color.FromArgb(230, 30, 30),
            2 => Color.FromArgb(220, 180, 40),
            3 => Color.FromArgb(200, 40, 140),
            4 => Color.FromArgb(230, 40, 200),
            _ => Color.FromArgb(100, 180, 255)
        };
        using var b = new SolidBrush(bg);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.FillEllipse(b, 10, 10, w - 20, h - 20);
        string label = id switch { 1 => "7", 2 => "x10", 3 => "Cherry", 4 => "Jackpot", _ => "?" };
        int fontSize = (label.Length <= 2) ? 96 : 36;
        using var font = new Font(FontFamily.GenericSansSerif, fontSize, System.Drawing.FontStyle.Bold);
        var sf = new StringFormat() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        using var brush2 = new SolidBrush(Color.White);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        g.DrawString(label, font, brush2, new RectangleF(0, 0, w, h), sf);
        return bmp;
    }

    int CreateTextureFromBitmap(Bitmap bmp)
    {
        int tex = GL.GenTexture();
        GL.BindTexture(TextureTarget.Texture2D, tex);
        GL.PixelStore(PixelStoreParameter.UnpackAlignment, 1);
        BitmapData data = bmp.LockBits(new System.Drawing.Rectangle(0, 0, bmp.Width, bmp.Height),
            ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        GL.TexImage2D(TextureTarget.Texture2D, 0, PixelInternalFormat.Rgba, data.Width, data.Height,
            0, OpenTK.Graphics.OpenGL4.PixelFormat.Bgra, PixelType.UnsignedByte, data.Scan0);
        bmp.UnlockBits(data);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
        return tex;
    }

    int CreateSimpleShader()
    {
        string vsrc = @"#version 330 core
layout(location = 0) in vec2 aPos;
layout(location = 1) in vec2 aTex;
uniform mat4 uProjection;
uniform mat4 uModel;
out vec2 vTex;
void main(){
    gl_Position = uProjection * uModel * vec4(aPos, 0.0, 1.0);
    vTex = aTex;
}";
        string fsrc = @"#version 330 core
in vec2 vTex;
out vec4 FragColor;
uniform sampler2D uTexture;
uniform vec4 uColor;
void main(){
    vec4 t = texture(uTexture, vTex);
    FragColor = t * uColor;
}";
        int v = GL.CreateShader(ShaderType.VertexShader);
        GL.ShaderSource(v, vsrc);
        GL.CompileShader(v);
        CheckShader(v);
        int f = GL.CreateShader(ShaderType.FragmentShader);
        GL.ShaderSource(f, fsrc);
        GL.CompileShader(f);
        CheckShader(f);
        int prog = GL.CreateProgram();
        GL.AttachShader(prog, v);
        GL.AttachShader(prog, f);
        GL.LinkProgram(prog);
        GL.DetachShader(prog, v);
        GL.DetachShader(prog, f);
        GL.DeleteShader(v);
        GL.DeleteShader(f);
        return prog;
    }

    void CheckShader(int id)
    {
        GL.GetShader(id, ShaderParameter.CompileStatus, out var ok);
        if (ok == 0)
        {
            var info = GL.GetShaderInfoLog(id);
            Console.WriteLine(info);
            throw new Exception(info);
        }
    }

    string FindAssetFile(string filename)
    {
        string candidate = Path.Combine(AppContext.BaseDirectory, "Assets", filename);
        if (File.Exists(candidate)) return Path.GetFullPath(candidate);
        candidate = Path.Combine(Environment.CurrentDirectory, "Assets", filename);
        if (File.Exists(candidate)) return Path.GetFullPath(candidate);
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (int depth = 0; depth < 6 && dir != null; depth++)
        {
            candidate = Path.Combine(dir.FullName, "Assets", filename);
            if (File.Exists(candidate)) return Path.GetFullPath(candidate);
            dir = dir.Parent;
        }
        dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (int depth = 0; depth < 6 && dir != null; depth++)
        {
            candidate = Path.Combine(dir.FullName, "Assets", filename);
            if (File.Exists(candidate)) return Path.GetFullPath(candidate);
            dir = dir.Parent;
        }
        return null;
    }

    int SymbolIndexByName(string name)
    {
        return name switch
        {
            "7" => 0,
            "x10" => 1,
            "Cherry" => 2,
            "Jackpot" => 3,
            _ => -1
        };
    }
}