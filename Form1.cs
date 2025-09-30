namespace FlappyBirdCSharp;

public partial class Form1 : Form
{
    private struct PipePair
    {
        public Rectangle Top;
        public Rectangle Bottom;
        public bool Scored;
    }

    private Rectangle player;
    private float playerVelocity;
    private float gravity = 1760f; // px/s^2 (was 2200)
    private float flapImpulse = -520f; // px/s (was -650)

    private List<PipePair> pipes = new List<PipePair>();
    private float pipeSpeed = 180f; // px/s
    private int pipeGap = 170;
    private int pipeWidth = 64;
    private double pipeSpawnIntervalSec = 1.35; // seconds
    private double spawnAccumulator;
    private Random random = new Random();

    private int score;
    private bool isGameOver;

    // Parallax city + ground
    private float cityOffset;
    private float citySpeedFactor = 0.2f; // slower, more subtle parallax
    private int groundHeight = 90;

    // Precomputed skyline for stability/realism
    private List<int> cityFarHeights = new List<int>();
    private List<int> cityNearHeights = new List<int>();
    private int cityTile = 60;
    private Bitmap? cachedCityBackground;
    private Bitmap? birdSprite;
    private float birdScale = 1.0f;

    // Wing animation
    private double wingPhase;
    private double wingBaseSpeed = 9.0; // rad/s
    private double wingBoostTimer;

    // Timing
    private System.Diagnostics.Stopwatch frameTimer = new System.Diagnostics.Stopwatch();

    public Form1()
    {
        InitializeComponent();
        this.SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        this.UpdateStyles();
        TryLoadBirdSprite();
        ResetGame();
    }

    private void ResetGame()
    {
        player = new Rectangle(80, this.ClientSize.Height / 2 - 20, 36, 26);
        playerVelocity = 0f;
        pipes.Clear();
        score = 0;
        isGameOver = false;
        spawnAccumulator = 0;
        cityOffset = 0f;

        // Precompute skyline once
        if (cityFarHeights.Count == 0 || cityNearHeights.Count == 0)
        {
            var rng = new Random(42);
            int count = 120;
            cityFarHeights.Clear();
            cityNearHeights.Clear();
            for (int i = 0; i < count; i++)
            {
                cityFarHeights.Add(rng.Next(60, 140));
                cityNearHeights.Add(rng.Next(80, 180));
            }
        }
        // Ensure sprite is (re)loaded after player size is known
        TryLoadBirdSprite();
        SpawnPipe();
        frameTimer.Restart();
        RebuildCachedBackground();
        this.timer1.Start();
    }

    private void SpawnPipe()
    {
        int minTop = 60;
        int minBottom = 60;
        int maxTopHeight = this.ClientSize.Height - pipeGap - minBottom;
        int topHeight = random.Next(minTop, Math.Max(minTop + 1, maxTopHeight));
        Rectangle topPipe = new Rectangle(this.ClientSize.Width, 0, pipeWidth, topHeight);
        int bottomHeight = this.ClientSize.Height - groundHeight - (topHeight + pipeGap);
        Rectangle bottomPipe = new Rectangle(this.ClientSize.Width, topHeight + pipeGap, pipeWidth, bottomHeight);
        pipes.Add(new PipePair { Top = topPipe, Bottom = bottomPipe, Scored = false });
    }

    private void GameLoop_Tick(object? sender, EventArgs e)
    {
        if (isGameOver) return;

        // Delta time (seconds)
        double dt = frameTimer.Elapsed.TotalSeconds;
        if (dt <= 0) dt = 0.016;
        if (dt > 0.05) dt = 0.05; // clamp to avoid big jumps
        frameTimer.Restart();

        // Gravity and player movement (integer integrator for stable FPS)
        playerVelocity += (float)(gravity * dt);
        int dy = (int)(playerVelocity * dt);
        player.Y += dy;

        // Parallax city movement
        cityOffset += (float)(pipeSpeed * citySpeedFactor * dt);
        if (cityOffset > this.ClientSize.Width) cityOffset -= this.ClientSize.Width;

        // Wing phase advance
        double wingSpeed = wingBaseSpeed + (wingBoostTimer > 0 ? 7.0 : 0.0);
        wingPhase += wingSpeed * dt;
        if (wingPhase > Math.PI * 2) wingPhase -= Math.PI * 2;
        if (wingBoostTimer > 0) wingBoostTimer -= dt;

        // Spawn pipes
        spawnAccumulator += dt;
        if (spawnAccumulator >= pipeSpawnIntervalSec)
        {
            SpawnPipe();
            spawnAccumulator = 0;
        }

        // Move pipes and remove off-screen
        int dx = (int)Math.Round(pipeSpeed * dt);
        for (int i = 0; i < pipes.Count; i++)
        {
            var pair = pipes[i];
            pair.Top.X -= dx;
            pair.Bottom.X -= dx;

            // Scoring: when the bird fully passes the right edge of pipes once
            if (!pair.Scored && player.Left > pair.Top.Right)
            {
                pair.Scored = true;
                score++;
            }

            pipes[i] = pair;
        }
        pipes.RemoveAll(p => p.Top.Right < -pipeWidth);

        // Collisions: ceiling and ground
        if (player.Top < 0 || player.Bottom > this.ClientSize.Height - groundHeight)
        {
            EndGame();
        }

        // Collisions: pipes
        foreach (var p in pipes)
        {
            if (player.IntersectsWith(p.Top) || player.IntersectsWith(p.Bottom))
            {
                EndGame();
                break;
            }
        }

        // Paint with speed-oriented settings
        this.Invalidate();
    }

    private void EndGame()
    {
        isGameOver = true;
        this.timer1.Stop();
        this.Invalidate();
    }

    private void Form1_Paint(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighSpeed;
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Low;
        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighSpeed;

        // Draw cached background (sky + city + ground)
        if (cachedCityBackground == null || cachedCityBackground.Width != this.ClientSize.Width || cachedCityBackground.Height != this.ClientSize.Height)
        {
            RebuildCachedBackground();
        }
        if (cachedCityBackground != null)
        {
            g.DrawImageUnscaled(cachedCityBackground, 0, 0);
        }

        // Pipes with cap and outline
        DrawPipes(g);

        // Player (bird)
        DrawBird(g);

        // HUD: Score
        DrawScore(g);

        // Game over overlay
        if (isGameOver)
        {
            using (var fade = new SolidBrush(Color.FromArgb(140, 0, 0, 0)))
            {
                g.FillRectangle(fade, this.ClientRectangle);
            }
            using (var titleFont = new Font("Segoe UI", 26, FontStyle.Bold))
            using (var infoFont = new Font("Segoe UI", 14, FontStyle.Regular))
            {
                string title = "Oyun Bitti";
                string info1 = $"Skor: {score}";
                string info2 = "Yeniden baslat: R veya Enter";
                string info3 = "Cikis: Esc";
                var szT = g.MeasureString(title, titleFont);
                var sz1 = g.MeasureString(info1, infoFont);
                var sz2 = g.MeasureString(info2, infoFont);
                var sz3 = g.MeasureString(info3, infoFont);
                float cx = this.ClientSize.Width / 2f;
                float cy = this.ClientSize.Height / 2f;
                g.DrawString(title, titleFont, Brushes.Black, cx - szT.Width/2 + 2, cy - szT.Height - 10 + 2);
                g.DrawString(title, titleFont, Brushes.White, cx - szT.Width/2, cy - szT.Height - 10);
                g.DrawString(info1, infoFont, Brushes.White, cx - sz1.Width/2, cy + 10);
                g.DrawString(info2, infoFont, Brushes.White, cx - sz2.Width/2, cy + 34);
                g.DrawString(info3, infoFont, Brushes.White, cx - sz3.Width/2, cy + 56);
            }
        }
    }

    private void DrawScore(Graphics g)
    {
        using (var font = new Font("Segoe UI", 20, FontStyle.Bold))
        using (var textBrush = new SolidBrush(Color.White))
        {
            string text = score.ToString();
            var size = g.MeasureString(text, font);
            float x = (this.ClientSize.Width - size.Width) / 2;
            float y = 20;
            g.DrawString(text, font, Brushes.Black, x + 2, y + 2);
            g.DrawString(text, font, textBrush, x, y);
        }
    }

    private void DrawBird(Graphics g)
    {
        // If sprite exists, draw it with simple bob/tilt; else, draw vector bird with flapping wings
        if (birdSprite != null)
        {
            float flapY = (float)(Math.Sin(wingPhase) * 2.0);
            if (birdScale <= 0.001f)
            {
                birdScale = Math.Min((float)player.Width / birdSprite.Width, (float)player.Height / birdSprite.Height);
            }
            int drawW = (int)Math.Max(1, birdSprite.Width * birdScale);
            int drawH = (int)Math.Max(1, birdSprite.Height * birdScale);
            var dest = new Rectangle(player.X, player.Y + (int)flapY, drawW, drawH);
            var ia = new System.Drawing.Imaging.ImageAttributes();
            // Beyaz ve acik gri tonlarini yarı saydamlastirma (color key yerine alpha ile yumusatma)
            float tol = 0.12f; // esik
            Color low = Color.FromArgb(255, (int)(255 * (1 - tol)), (int)(255 * (1 - tol)), (int)(255 * (1 - tol)));
            ia.SetColorKey(low, Color.White);
            g.DrawImage(birdSprite, dest, 0, 0, birdSprite.Width, birdSprite.Height, GraphicsUnit.Pixel, ia);
            return;
        }

        // Wings (draw behind body) with flap animation
        float wFlapY = (float)(Math.Sin(wingPhase) * 6.0);
        float flapScale = 1.0f + 0.18f * (float)Math.Sin(wingPhase - Math.PI / 2);
        using (var wing = new SolidBrush(Color.Crimson))
        using (var wingOutline = new Pen(Color.DarkRed, 2))
        {
            int wingW = (int)Math.Round(20 * flapScale);
            int wingH = (int)Math.Round(14 * flapScale);
            var leftWing = new Rectangle(player.X - 10, player.Y + player.Height/2 - 8 + (int)wFlapY, wingW, wingH);
            var rightWing = new Rectangle(player.X + player.Width - 10, player.Y + player.Height/2 - 8 - (int)wFlapY, wingW, wingH);
            g.FillEllipse(wing, leftWing);
            g.DrawEllipse(wingOutline, leftWing);
            g.FillEllipse(wing, rightWing);
            g.DrawEllipse(wingOutline, rightWing);
        }

        // Body with slight gradient
        var bodyRect = player;
        using (var bodyGrad = new System.Drawing.Drawing2D.LinearGradientBrush(bodyRect, Color.Gold, Color.Orange, 90f))
        using (var outline = new Pen(Color.OrangeRed, 2))
        {
            g.FillEllipse(bodyGrad, bodyRect);
            g.DrawEllipse(outline, bodyRect);
        }

        // Belly highlight
        using (var highlight = new SolidBrush(Color.FromArgb(120, Color.White)))
        {
            var belly = new Rectangle(player.X + 6, player.Y + player.Height/2, player.Width - 14, player.Height/2 - 2);
            g.FillEllipse(highlight, belly);
        }

        // Eye and pupil
        using (var eye = new SolidBrush(Color.White))
        using (var pupil = new SolidBrush(Color.Black))
        using (var shine = new SolidBrush(Color.FromArgb(200, Color.White)))
        {
            var eyeRect = new Rectangle(player.X + player.Width - 14, player.Y + 6, 10, 10);
            g.FillEllipse(eye, eyeRect);
            g.FillEllipse(pupil, new Rectangle(eyeRect.X + 3, eyeRect.Y + 3, 4, 4));
            g.FillEllipse(shine, new Rectangle(eyeRect.X + 1, eyeRect.Y + 1, 3, 3));
        }

        // Beak
        using (var beak = new SolidBrush(Color.Orange))
        using (var beakEdge = new Pen(Color.DarkOrange, 1))
        {
            Point p1 = new Point(player.Right - 4, player.Y + player.Height/2 - 3);
            Point p2 = new Point(player.Right + 12, player.Y + player.Height/2);
            Point p3 = new Point(player.Right - 4, player.Y + player.Height/2 + 3);
            g.FillPolygon(beak, new Point[] { p1, p2, p3 });
            g.DrawPolygon(beakEdge, new Point[] { p1, p2, p3 });
        }

        // Crest and tail for a more flashy look
        using (var crest = new SolidBrush(Color.Crimson))
        using (var crestEdge = new Pen(Color.DarkRed, 1))
        using (var tail = new SolidBrush(Color.OrangeRed))
        using (var tailEdge = new Pen(Color.Firebrick, 1))
        {
            // crest
            var c1 = new Point(player.X + 6, player.Y + 4);
            var c2 = new Point(player.X + 14, player.Y - 6);
            var c3 = new Point(player.X + 20, player.Y + 2);
            g.FillPolygon(crest, new Point[] { c1, c2, c3 });
            g.DrawPolygon(crestEdge, new Point[] { c1, c2, c3 });

            // tail
            var t1 = new Point(player.X - 6, player.Y + player.Height/2 - 2);
            var t2 = new Point(player.X - 14, player.Y + player.Height/2 + 2);
            var t3 = new Point(player.X - 6, player.Y + player.Height/2 + 6);
            g.FillPolygon(tail, new Point[] { t1, t2, t3 });
            g.DrawPolygon(tailEdge, new Point[] { t1, t2, t3 });
        }
    }

    private void DrawPipes(Graphics g)
    {
        foreach (var p in pipes)
        {
            DrawSinglePipe(g, p.Top, true);
            DrawSinglePipe(g, p.Bottom, false);
        }
    }

    private void DrawSinglePipe(Graphics g, Rectangle r, bool isTop)
    {
        var baseColor = Color.FromArgb(80, 200, 120);
        var dark = Color.FromArgb(40, 160, 90);
        using (var grad = new System.Drawing.Drawing2D.LinearGradientBrush(r, baseColor, dark, System.Drawing.Drawing2D.LinearGradientMode.Horizontal))
        using (var outline = new Pen(Color.FromArgb(20, 120, 60), 3))
        using (var capBrush = new SolidBrush(Color.FromArgb(90, 210, 130)))
        using (var capOutline = new Pen(Color.FromArgb(20, 120, 60), 3))
        {
            g.FillRectangle(grad, r);
            g.DrawRectangle(outline, r);

            // cap
            int capHeight = 20;
            Rectangle cap = isTop ? new Rectangle(r.X - 6, r.Bottom - capHeight, r.Width + 12, capHeight)
                                  : new Rectangle(r.X - 6, r.Y, r.Width + 12, capHeight);
            g.FillRectangle(capBrush, cap);
            g.DrawRectangle(capOutline, cap);
        }
    }

    private void DrawGround(Graphics g)
    {
        int y = this.ClientSize.Height - groundHeight;
        using (var grass = new SolidBrush(Color.FromArgb(90, 200, 100)))
        using (var dirt = new SolidBrush(Color.FromArgb(180, 140, 90)))
        using (var stripe = new SolidBrush(Color.FromArgb(200, 230, 140)))
        {
            g.FillRectangle(dirt, 0, y + 30, this.ClientSize.Width, groundHeight - 30);
            g.FillRectangle(grass, 0, y, this.ClientSize.Width, 34);
            // stripes
            for (int x = 0; x < this.ClientSize.Width; x += 30)
            {
                g.FillRectangle(stripe, x, y + 24, 18, 6);
            }
        }
    }

    private void DrawCityParallax(Graphics g)
    {
        int horizon = this.ClientSize.Height - groundHeight - 10;
        int tile = cityTile;
        float offset = cityOffset % tile;

        using (var farBrush = new SolidBrush(Color.FromArgb(84, 124, 184)))
        using (var nearBrush = new SolidBrush(Color.FromArgb(64, 104, 168)))
        {
            int farCount = this.ClientSize.Width / tile + 4;
            for (int i = -1; i <= farCount; i++)
            {
                int x = (int)(i * tile - offset);
                int idx = ((i % cityFarHeights.Count) + cityFarHeights.Count) % cityFarHeights.Count;
                int h = cityFarHeights[idx];
                g.FillRectangle(farBrush, x, horizon - h - 18, tile - 8, h);
            }

            float nearOffset = (offset * 1.15f) % tile;
            int nearCount = this.ClientSize.Width / tile + 4;
            for (int i = -1; i <= nearCount; i++)
            {
                int x = (int)(i * tile - nearOffset);
                int idx = (((i + 7) % cityNearHeights.Count) + cityNearHeights.Count) % cityNearHeights.Count;
                int h = cityNearHeights[idx];
                g.FillRectangle(nearBrush, x, horizon - h, tile - 10, h);
            }
        }
    }

    private void RebuildCachedBackground()
    {
        cachedCityBackground?.Dispose();
        if (this.ClientSize.Width <= 0 || this.ClientSize.Height <= 0) return;
        cachedCityBackground = new Bitmap(this.ClientSize.Width, this.ClientSize.Height);
        using (var g = Graphics.FromImage(cachedCityBackground))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

            // Sky gradient
            using (var sky = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, this.ClientSize.Width, this.ClientSize.Height),
                Color.FromArgb(120, 190, 255), Color.FromArgb(180, 230, 255), System.Drawing.Drawing2D.LinearGradientMode.Vertical))
            {
                g.FillRectangle(sky, 0, 0, this.ClientSize.Width, this.ClientSize.Height);
            }

            // Static city silhouettes (no scrolling)
            int horizon = this.ClientSize.Height - groundHeight - 10;
            int tile = cityTile;
            using (var farBrush = new SolidBrush(Color.FromArgb(84, 124, 184)))
            using (var nearBrush = new SolidBrush(Color.FromArgb(64, 104, 168)))
            {
                int farCount = this.ClientSize.Width / tile + 2;
                for (int i = 0; i <= farCount; i++)
                {
                    int idx = (i % cityFarHeights.Count + cityFarHeights.Count) % cityFarHeights.Count;
                    int h = cityFarHeights[idx];
                    int x = i * tile;
                    g.FillRectangle(farBrush, x, horizon - h - 18, tile - 8, h);
                }

                int nearCount = this.ClientSize.Width / tile + 2;
                for (int i = 0; i <= nearCount; i++)
                {
                    int idx = ((i + 7) % cityNearHeights.Count + cityNearHeights.Count) % cityNearHeights.Count;
                    int h = cityNearHeights[idx];
                    int x = i * tile;
                    g.FillRectangle(nearBrush, x, horizon - h, tile - 10, h);
                }
            }

            // Ground
            DrawGround(g);
        }
    }

    private void Form1_Resize(object? sender, EventArgs e)
    {
        RebuildCachedBackground();
    }

    private void TryLoadBirdSprite()
    {
        try
        {
            string assetsDir = Path.Combine(AppContext.BaseDirectory, "Assets");
            if (!Directory.Exists(assetsDir)) return;

            string[] candidates = Directory.GetFiles(assetsDir)
                .Where(p => p.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                         || p.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
                         || p.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase))
                .ToArray();

            if (candidates.Length == 0) return;

            // Prefer file that contains "bird" in its name; else first
            string? pick = candidates.FirstOrDefault(p => Path.GetFileName(p).ToLowerInvariant().Contains("bird"))
                          ?? candidates[0];

            birdSprite?.Dispose();
            using (var loaded = new Bitmap(pick))
            {
                // Transparan olmayan sprite'lardaki beyaz fonu şeffaf yap
                try { loaded.MakeTransparent(loaded.GetPixel(0, 0)); } catch { loaded.MakeTransparent(Color.White); }
                birdSprite = new Bitmap(loaded);
            }
            birdScale = Math.Min((float)player.Width / birdSprite.Width, (float)player.Height / birdSprite.Height);
        }
        catch
        {
            // ignore asset load errors and fall back to vector
        }
    }

    private void Form1_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space)
        {
            playerVelocity = flapImpulse;
            wingBoostTimer = 0.25;
        }
        else if (e.KeyCode == Keys.F5)
        {
            TryLoadBirdSprite();
        }
        else if (e.KeyCode == Keys.R && isGameOver)
        {
            ResetGame();
        }
        else if (e.KeyCode == Keys.Enter && isGameOver)
        {
            ResetGame();
        }
        else if (e.KeyCode == Keys.Escape && isGameOver)
        {
            this.Close();
        }
    }

    private void Form1_KeyUp(object? sender, KeyEventArgs e)
    {
        // no-op currently
    }
}
