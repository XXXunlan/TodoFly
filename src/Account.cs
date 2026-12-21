using System.Security.Cryptography;
using System.Text;
namespace TodoFly;

internal static class Vault
{
    internal static string Home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TodoFly");
    public static string FileFor(string file) => Path.Combine(Home, file);
    public static void Save(string file, byte[] bytes)
    {
        Directory.CreateDirectory(Home);
        var dest = FileFor(file);
        var tmp = dest + "." + Guid.NewGuid() + ".tmp";
        File.WriteAllBytes(tmp, ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser));
        File.Move(tmp, dest, true);
    }
    public static byte[] Read(string file) =>
        ProtectedData.Unprotect(File.ReadAllBytes(FileFor(file)), null, DataProtectionScope.CurrentUser);
    public static string Token() => File.Exists(FileFor("account.dat")) ? Encoding.UTF8.GetString(Read("account.dat")) : "";
    public static string Key(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}

internal static class Web
{
    public static readonly HttpClient Client = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        PooledConnectionLifetime = TimeSpan.FromMinutes(10),
        AutomaticDecompression = System.Net.DecompressionMethods.All
    })
    { BaseAddress = new Uri("https://api.todoist.com/api/v1/"), Timeout = TimeSpan.FromSeconds(18) };
    public static HttpRequestMessage Post(string token, string path, HttpContent content)
    {
        var msg = new HttpRequestMessage(HttpMethod.Post, path) { Content = content };
        msg.Headers.Authorization = new("Bearer", token);
        return msg;
    }
    public static void Open(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch { MessageBox.Show("无法打开链接，请检查默认浏览器。", "TodoFly"); }
    }
}

internal sealed class Account : Window
{
    readonly PasswordBox box = new() { Height = 38, MaxLength = 512, VerticalContentAlignment = VerticalAlignment.Center };
    readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new(0, 12, 0, 18), Opacity = .8 };
    readonly Button connect = new() { Content = "验证并连接", IsDefault = true, Padding = new(20, 8, 20, 8), Background = new SolidColorBrush(Color.FromRgb(196, 50, 42)), Foreground = Brushes.White };
    bool cancelled;
    public bool Saved { get; private set; }
    public Account()
    {
        Title = "TodoFly · 连接 Todoist"; Width = 406; SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen; ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        FontFamily = new("Segoe UI Variable Text, Microsoft YaHei UI"); FontSize = 14;
        var body = new StackPanel { Margin = new(26, 22, 26, 24) };
        Content = body;
        body.Children.Add(new TextBlock { Text = "连接 Todoist", FontWeight = FontWeights.SemiBold, FontSize = 24 });
        body.Children.Add(new TextBlock { Text = "在 Todoist 的「设置 › 集成 › 开发者」中复制个人 API Token，然后粘贴到下方。", TextWrapping = TextWrapping.Wrap, LineHeight = 23, Margin = new(0, 10, 0, 16) });
        body.Children.Add(box);
        status.Text = "仅保存在本机，使用当前 Windows 账户加密。";
        body.Children.Add(status);
        var buttons = new DockPanel();
        var help = new Button { Content = "查找 Token  ↗", Padding = new(12, 8, 12, 8) };
        help.Click += (_, _) => Web.Open("https://todoist.com/app/settings/integrations/developer");
        buttons.Children.Add(help);
        connect.HorizontalAlignment = HorizontalAlignment.Right;
        buttons.Children.Add(connect); body.Children.Add(buttons);
        connect.Click += Connect;
        Loaded += (_, _) => box.Focus();
        Closed += (_, _) => { cancelled = true; box.Clear(); };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
    }
    async void Connect(object sender, RoutedEventArgs e)
    {
        var token = box.Password.Trim();
        if (token.Length < 10 || token.Any(c => c < 33 || c > 126)) { status.Text = "请粘贴完整的个人 API Token。"; return; }
        status.Text = "正在验证…"; connect.IsEnabled = box.IsEnabled = false;
        try
        {
            using var req = Web.Post(token, "sync", new FormUrlEncodedContent(new Dictionary<string, string> { { "sync_token", "*" }, { "resource_types", "[\"projects\"]" } }));
            using var resp = await Web.Client.SendAsync(req);
            if (!resp.IsSuccessStatusCode)
            {
                status.Text = (int)resp.StatusCode switch { 401 or 403 => "Token 无效，请重新复制。", 429 => "请求过于频繁，请稍后再试。", _ => "Todoist 暂时不可用，请稍后重试。" }; return;
            }
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsByteArrayAsync());
            if (cancelled) return;
            if (!doc.RootElement.TryGetProperty("sync_token", out _)) { status.Text = "验证失败，请重试。"; return; }
            Vault.Save("account.dat", Encoding.UTF8.GetBytes(token));
            Saved = true;
            Close();
        }
        catch (Exception ex) { status.Text = ex is IOException or UnauthorizedAccessException or CryptographicException ? "无法加密保存，请检查本地权限。" : "连接失败，请检查网络后重试。"; }
        finally { connect.IsEnabled = box.IsEnabled = true; }
    }
}
