using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using MyMcLauncher.Models;

namespace MyMcLauncher
{
    public partial class MainWindow : Window
    {
        private string minecraftPath = "";
        private bool isRegistered = false;
        private Process? runningGameProcess = null;
        private static readonly HttpClient http = new HttpClient();
        private static readonly string ModrinthApi = "https://api.modrinth." + "com/v2";

        public MainWindow()
        {
            InitializeComponent();
            if (!http.DefaultRequestHeaders.Contains("User-Agent"))
                http.DefaultRequestHeaders.Add("User-Agent", "MyMcLauncher/2.0");
            LoadConfig();
        }

        private void LoadConfig()
        {
            if (File.Exists("user.txt"))
            {
                isRegistered = true;
                RegStatusText.Text = $"Аккаунт: {File.ReadAllText("user.txt")}";
            }

            if (File.Exists("config.txt"))
                minecraftPath = File.ReadAllText("config.txt").Trim();
            else
            {
                string def = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ".minecraft");
                if (Directory.Exists(def)) minecraftPath = def;
            }

            MinecraftPathBox.Text = minecraftPath;
            if (File.Exists("nick.txt")) NicknameBox.Text = File.ReadAllText("nick.txt").Trim();
            RefreshProfilesList();
        }

        private void RefreshProfilesList()
        {
            HomeProfileCombo.Items.Clear();
            ModsProfileCombo.Items.Clear();
            VersionsListBox.Items.Clear();
            TopVersionTabsPanel.Children.Clear();

            if (string.IsNullOrEmpty(minecraftPath)) return;

            string versionsDir = Path.Combine(minecraftPath, "versions");
            if (Directory.Exists(versionsDir))
            {
                foreach (string dir in Directory.GetDirectories(versionsDir))
                {
                    string name = Path.GetFileName(dir);
                    HomeProfileCombo.Items.Add(name);
                    ModsProfileCombo.Items.Add(name);
                    VersionsListBox.Items.Add(name);

                    var tabBtn = new Button
                    {
                        Content = name,
                        Height = 28,
                        Padding = new Thickness(12, 0, 12, 0),
                        Margin = new Thickness(0, 0, 6, 0),
                        Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#282B36")),
                        Foreground = Brushes.White,
                        BorderThickness = new Thickness(0),
                        FontSize = 12
                    };
                    tabBtn.Click += (s, e) => SelectActiveProfile(name);
                    TopVersionTabsPanel.Children.Add(tabBtn);
                }

                if (HomeProfileCombo.Items.Count > 0)
                {
                    string last = HomeProfileCombo.Items[HomeProfileCombo.Items.Count - 1].ToString() ?? "";
                    SelectActiveProfile(last);
                }
            }
        }

        private void SelectActiveProfile(string profileName)
        {
            if (string.IsNullOrEmpty(profileName)) return;
            HomeProfileCombo.SelectedItem = profileName;
            ModsProfileCombo.SelectedItem = profileName;
            VersionsListBox.SelectedItem = profileName;
            HeroVersionTitle.Text = profileName;

            string modsDir = Path.Combine(minecraftPath, "versions", profileName, "mods");
            int count = Directory.Exists(modsDir) ? Directory.GetFiles(modsDir, "*.jar").Length : 0;
            HeroModsCountText.Text = $"Установлено модов: {count}";
            LaunchProgressBar.Value = count > 0 ? 50 : 25;
        }

        private void HomeProfileCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (HomeProfileCombo.SelectedItem is string name) SelectActiveProfile(name);
        }

        private void VersionsListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            InstalledModsListBox.Items.Clear();
            if (VersionsListBox.SelectedItem is not string profile) return;

            VersionModsHeader.Text = $"Моды версии {profile}:";
            string modsDir = Path.Combine(minecraftPath, "versions", profile, "mods");
            if (Directory.Exists(modsDir))
            {
                foreach (string file in Directory.GetFiles(modsDir))
                    InstalledModsListBox.Items.Add(Path.GetFileName(file));
            }
        }

        private async void CreateVersionBtn_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(minecraftPath))
            {
                MessageBox.Show("Сначала укажите папку .minecraft в Настройках!");
                return;
            }

            string folderName = NewProfileNameBox.Text.Trim();
            string mcVer = (BaseMcVersionCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "1.20.1";
            if (string.IsNullOrEmpty(folderName)) return;

            CreateVersionBtn.IsEnabled = false;
            CreateVersionBtn.Content = "Скачивание...";

            try
            {
                string versionDir = Path.Combine(minecraftPath, "versions", folderName);
                Directory.CreateDirectory(versionDir);
                Directory.CreateDirectory(Path.Combine(versionDir, "mods"));
                Directory.CreateDirectory(Path.Combine(versionDir, "resourcepacks"));
                Directory.CreateDirectory(Path.Combine(versionDir, "shaderpacks"));

                string manifestUrl = "https://piston-meta.mojang." + "com/mc/game/version_manifest_v2.json";
                string manifestJson = await http.GetStringAsync(manifestUrl);

                string? versionMetaUrl = null;
                using (JsonDocument mDoc = JsonDocument.Parse(manifestJson))
                {
                    foreach (JsonElement v in mDoc.RootElement.GetProperty("versions").EnumerateArray())
                    {
                        if (v.GetProperty("id").GetString() == mcVer)
                        {
                            versionMetaUrl = v.GetProperty("url").GetString();
                            break;
                        }
                    }
                }

                if (string.IsNullOrEmpty(versionMetaUrl)) return;

                string verJsonText = await http.GetStringAsync(versionMetaUrl);
                string patchedJson = verJsonText.Replace($"\"id\": \"{mcVer}\"", $"\"id\": \"{folderName}\"");
                await File.WriteAllTextAsync(Path.Combine(versionDir, $"{folderName}.json"), patchedJson);

                using (JsonDocument vDoc = JsonDocument.Parse(verJsonText))
                {
                    string clientJarUrl = vDoc.RootElement.GetProperty("downloads").GetProperty("client").GetProperty("url").GetString() ?? "";
                    if (!string.IsNullOrEmpty(clientJarUrl))
                    {
                        byte[] jarBytes = await http.GetByteArrayAsync(clientJarUrl);
                        await File.WriteAllBytesAsync(Path.Combine(versionDir, $"{folderName}.jar"), jarBytes);
                    }
                }

                RefreshProfilesList();
                SelectActiveProfile(folderName);
                MessageBox.Show($"Версия '{folderName}' ({mcVer}) успешно создана и скачана!");
            }
            catch (Exception ex) { MessageBox.Show("Ошибка создания версии: " + ex.Message); }
            finally
            {
                CreateVersionBtn.IsEnabled = true;
                CreateVersionBtn.Content = "+ Создать и скачать";
            }
        }
        private void DeleteSelectedVersion_Click(object sender, RoutedEventArgs e)
        {
            if (VersionsListBox.SelectedItem is not string profile) return;
            var res = MessageBox.Show($"Удалить папку версии '{profile}' со всеми модами?", "Удаление", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (res == MessageBoxResult.Yes)
            {
                string dir = Path.Combine(minecraftPath, "versions", profile);
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                RefreshProfilesList();
            }
        }

        private void GoAddModForVersion_Click(object sender, RoutedEventArgs e)
        {
            if (VersionsListBox.SelectedItem is string profile) ModsProfileCombo.SelectedItem = profile;
            NavMods_Click(sender, e);
        }

        private void HideAllPanels()
        {
            HomePanel.Visibility = Visibility.Collapsed;
            ModsPanel.Visibility = Visibility.Collapsed;
            VersionsPanel.Visibility = Visibility.Collapsed;
            SettingsPanel.Visibility = Visibility.Collapsed;
            RegisterPanel.Visibility = Visibility.Collapsed;
        }

        private void NavHome_Click(object sender, RoutedEventArgs e) { HideAllPanels(); HomePanel.Visibility = Visibility.Visible; }
        private void NavVersions_Click(object sender, RoutedEventArgs e) { HideAllPanels(); VersionsPanel.Visibility = Visibility.Visible; }
        private void NavSettings_Click(object sender, RoutedEventArgs e) { HideAllPanels(); SettingsPanel.Visibility = Visibility.Visible; }
        private void NavRegister_Click(object sender, RoutedEventArgs e) { HideAllPanels(); RegisterPanel.Visibility = Visibility.Visible; }

        private async void NavMods_Click(object sender, RoutedEventArgs e)
        {
            if (!isRegistered)
            {
                MessageBox.Show("Для скачивания модов укажите почту во вкладке Аккаунт!");
                HideAllPanels();
                RegisterPanel.Visibility = Visibility.Visible;
                return;
            }
            HideAllPanels();
            ModsPanel.Visibility = Visibility.Visible;
            if (ModsListControl.ItemsSource == null) await LoadModsFromApi();
        }

        private void SideSearch_GotFocus(object sender, RoutedEventArgs e)
        {
            if (SideSearchBox.Text == "Быстрый поиск...") SideSearchBox.Text = "";
        }

        private async void SideSearch_KeyUp(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && !string.IsNullOrWhiteSpace(SideSearchBox.Text))
            {
                SearchBox.Text = SideSearchBox.Text.Trim();
                if (!isRegistered) { NavRegister_Click(sender, e); return; }
                HideAllPanels();
                ModsPanel.Visibility = Visibility.Visible;
                await LoadModsFromApi();
            }
        }

        private async void FilterCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ModsPanel != null && ModsPanel.Visibility == Visibility.Visible) await LoadModsFromApi();
        }

        private async void SearchMods_Click(object sender, RoutedEventArgs e) => await LoadModsFromApi();

        private async void ModsListControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ModsListControl.SelectedItem is not ModItem item) return;
            DetailTitle.Text = item.Title;
            DetailBody.Text = "Загрузка описания...";
            try
            {
                DetailIcon.Source = !string.IsNullOrEmpty(item.IconUrl) ? new BitmapImage(new Uri(item.IconUrl)) : null;
                string json = await http.GetStringAsync($"{ModrinthApi}/project/{item.ProjectId}");
                using JsonDocument doc = JsonDocument.Parse(json);
                string bodyText = doc.RootElement.TryGetProperty("body", out var bProp) ? (bProp.GetString() ?? "") : item.Description;
                DetailBody.Text = Regex.Replace(bodyText, @"[#*`\[\]\(\)!]", "");
            }
            catch { DetailBody.Text = item.Description; }
        }

        private async Task LoadModsFromApi()
        {
            try
            {
                string type = (CategoryCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "mod";
                string ver = (McVersionCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "26.3";
                string query = SearchBox.Text.Trim();

                string facets = $"[[\"project_type:{type}\"],[\"versions:{ver}\"]]";
                string url = $"{ModrinthApi}/search?query={Uri.EscapeDataString(query)}&facets={Uri.EscapeDataString(facets)}&limit=20";
                string json = await http.GetStringAsync(url);

                string profile = ModsProfileCombo.SelectedItem?.ToString() ?? "";
                string subfolder = type switch { "resourcepack" => "resourcepacks", "shader" => "shaderpacks", "modpack" => "modpacks", _ => "mods" };
                string checkDir = Path.Combine(minecraftPath, "versions", profile, subfolder);
                string[] existingFiles = Directory.Exists(checkDir) ? Directory.GetFiles(checkDir) : Array.Empty<string>();

                var list = new List<ModItem>();
                using JsonDocument doc = JsonDocument.Parse(json);
                foreach (JsonElement hit in doc.RootElement.GetProperty("hits").EnumerateArray())
                {
                    string slug = hit.TryGetProperty("slug", out var sl) ? (sl.GetString() ?? "").ToLower() : "";
                    string title = hit.GetProperty("title").GetString() ?? "";
                    bool installed = false;

                    foreach (string f in existingFiles)
                    {
                        string fn = Path.GetFileNameWithoutExtension(f).ToLower();
                        if ((!string.IsNullOrEmpty(slug) && fn.Contains(slug)) || fn.Contains(title.ToLower().Replace(" ", "")))
                        {
                            installed = true;
                            break;
                        }
                    }

                    list.Add(new ModItem
                    {
                        ProjectId = hit.GetProperty("project_id").GetString() ?? "",
                        Title = title,
                        Description = hit.GetProperty("description").GetString() ?? "",
                        IconUrl = hit.TryGetProperty("icon_url", out var ic) ? (ic.GetString() ?? "") : "",
                        AddBtnVisibility = installed ? Visibility.Collapsed : Visibility.Visible,
                        InstalledVisibility = installed ? Visibility.Visible : Visibility.Collapsed
                    });
                }
                ModsListControl.ItemsSource = list;
            }
            catch (Exception ex) { MessageBox.Show("Ошибка загрузки: " + ex.Message); }
        }
        private async void DownloadModItem_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn || btn.Tag is not string projectId) return;
            string profile = ModsProfileCombo.SelectedItem?.ToString() ?? "";
            if (string.IsNullOrEmpty(minecraftPath) || string.IsNullOrEmpty(profile)) return;

            btn.IsEnabled = false;
            btn.Content = "Качаю...";

            try
            {
                string ver = (McVersionCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "26.3";
                string verUrl = $"{ModrinthApi}/project/{projectId}/version?game_versions={Uri.EscapeDataString($"[\"{ver}\"]")}";
                string json = await http.GetStringAsync(verUrl);
                using JsonDocument doc = JsonDocument.Parse(json);
                var arr = doc.RootElement;
                if (arr.GetArrayLength() == 0) { btn.Content = "Нет версии"; return; }

                JsonElement fileObj = arr[0].GetProperty("files")[0];
                string downloadUrl = fileObj.GetProperty("url").GetString() ?? "";
                string fileName = fileObj.GetProperty("filename").GetString() ?? "mod.jar";

                string type = (CategoryCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "mod";
                string subfolder = type switch { "resourcepack" => "resourcepacks", "shader" => "shaderpacks", "modpack" => "modpacks", _ => "mods" };
                string targetDir = Path.Combine(minecraftPath, "versions", profile, subfolder);
                Directory.CreateDirectory(targetDir);

                byte[] bytes = await http.GetByteArrayAsync(downloadUrl);
                await File.WriteAllBytesAsync(Path.Combine(targetDir, fileName), bytes);
                btn.Visibility = Visibility.Collapsed;
                SelectActiveProfile(profile);
                await LoadModsFromApi();
            }
            catch (Exception ex) { MessageBox.Show("Ошибка: " + ex.Message); btn.IsEnabled = true; }
        }

        private void ThemeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (RootGrid == null || SideBar == null) return;
            bool isLight = ThemeCombo.SelectedIndex == 1;
            RootGrid.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#F1F5F9" : "#16171D"));
            SideBar.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#FFFFFF" : "#1E2028"));
        }

        private void ButtonSizeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (BtnHome == null) return;
            double h = ButtonSizeCombo.SelectedIndex switch { 0 => 28, 2 => 44, _ => 34 };
            BtnHome.Height = BtnMods.Height = BtnVersions.Height = BtnSettings.Height = BtnAccount.Height = BtnExit.Height = h;
            MainPlayButton.Height = h + 4;
        }

        private void SelectFolder_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFolderDialog { Title = "Выберите папку .minecraft" };
            if (dialog.ShowDialog() == true)
            {
                minecraftPath = dialog.FolderName;
                MinecraftPathBox.Text = minecraftPath;
                File.WriteAllText("config.txt", minecraftPath);
                RefreshProfilesList();
            }
        }

        private void ResetPlayButton()
        {
            runningGameProcess = null;
            MainPlayButton.Content = "▶ Запустить";
            MainPlayButton.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#10B981"));
            LaunchProgressBar.Value = 50;
        }

        private void PlayButton_Click(object sender, RoutedEventArgs e)
        {
            if (runningGameProcess != null && !runningGameProcess.HasExited)
            {
                try { runningGameProcess.Kill(true); } catch { }
                ResetPlayButton();
                return;
            }

            string profile = HomeProfileCombo.SelectedItem?.ToString() ?? "";
            if (string.IsNullOrEmpty(minecraftPath) || string.IsNullOrEmpty(profile)) return;

            string versionDir = Path.Combine(minecraftPath, "versions", profile);
            string jsonPath = Path.Combine(versionDir, $"{profile}.json");
            string versionJar = Path.Combine(versionDir, $"{profile}.jar");
            if (!File.Exists(jsonPath)) { MessageBox.Show($"Не найден {profile}.json"); return; }

            string javaw = "javaw.exe";
            string runtimeDir = Path.Combine(minecraftPath, "runtime");
            if (Directory.Exists(runtimeDir))
            {
                var javas = Directory.GetFiles(runtimeDir, "javaw.exe", SearchOption.AllDirectories);
                if (javas.Length > 0) javaw = javas[javas.Length - 1];
            }

            try
            {
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(jsonPath));
                var root = doc.RootElement;
                string mainClass = root.GetProperty("mainClass").GetString() ?? "net.minecraft.client.main.Main";
                string assetIndex = root.TryGetProperty("assets", out var aProp) ? (aProp.GetString() ?? "legacy") : "legacy";

                var cpList = new List<string>();
                string libsRoot = Path.Combine(minecraftPath, "libraries");
                if (root.TryGetProperty("libraries", out var libs))
                {
                    foreach (var lib in libs.EnumerateArray())
                    {
                        if (lib.TryGetProperty("downloads", out var dl) && dl.TryGetProperty("artifact", out var art))
                        {
                            string full = Path.Combine(libsRoot, (art.GetProperty("path").GetString() ?? "").Replace('/', Path.DirectorySeparatorChar));
                            if (File.Exists(full)) cpList.Add(full);
                        }
                        else if (lib.TryGetProperty("name", out var nameProp))
                        {
                            string[] parts = (nameProp.GetString() ?? "").Split(':');
                            if (parts.Length >= 3)
                            {
                                string full = Path.Combine(libsRoot, parts[0].Replace('.', Path.DirectorySeparatorChar), parts[1], parts[2], $"{parts[1]}-{parts[2]}.jar");
                                if (File.Exists(full)) cpList.Add(full);
                            }
                        }
                    }
                }
                if (File.Exists(versionJar)) cpList.Add(versionJar);

                string nativesDir = Path.Combine(versionDir, "natives");
                Directory.CreateDirectory(nativesDir);

                string nick = string.IsNullOrWhiteSpace(NicknameBox.Text) ? "Player" : NicknameBox.Text.Trim();
                File.WriteAllText("nick.txt", nick);

                var args = new List<string>
                {
                    "-Xmx4G", $"-Djava.library.path=\"{nativesDir}\"", $"-cp \"{string.Join(";", cpList)}\"",
                    mainClass, $"--username {nick}", $"--version \"{profile}\"", $"--gameDir \"{versionDir}\"",
                    $"--assetsDir \"{Path.Combine(minecraftPath, "assets")}\"", $"--assetIndex {assetIndex}",
                    $"--uuid {Guid.NewGuid():N}", "--accessToken 0", "--userType legacy"
                };

                runningGameProcess = Process.Start(new ProcessStartInfo { FileName = javaw, Arguments = string.Join(" ", args), WorkingDirectory = versionDir, UseShellExecute = false });
                if (runningGameProcess != null)
                {
                    runningGameProcess.EnableRaisingEvents = true;
                    runningGameProcess.Exited += (s, a) => Dispatcher.Invoke(ResetPlayButton);
                    MainPlayButton.Content = "⏹ Отмена";
                    MainPlayButton.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EF4444"));
                    LaunchProgressBar.Value = 100;
                }
            }
            catch (Exception ex) { MessageBox.Show("Ошибка запуска: " + ex.Message); }
        }

        private void QuickEmail_Click(object sender, RoutedEventArgs e)
        {
            string email = EmailBox.Text.Trim();
            if (!email.Contains("@")) return;
            File.WriteAllText("user.txt", email);
            isRegistered = true;
            RegStatusText.Text = $"Аккаунт: {email}";
        }

        private async void LoginViaBrowser_Click(object sender, RoutedEventArgs e)
        {
            using HttpListener listener = new HttpListener();
            listener.Prefixes.Add("http://localhost:54321/");
            listener.Start();
            string path = Path.Combine(Path.GetTempPath(), "mc_login.html");
            File.WriteAllText(path, "<form action='http://localhost:54321/auth'><input name='email' placeholder='Email'/><button>OK</button></form>", Encoding.UTF8);
            Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });

            var ctx = await listener.GetContextAsync();
            string? email = ctx.Request.QueryString["email"];
            byte[] buf = Encoding.UTF8.GetBytes("OK! Close tab.");
            ctx.Response.ContentLength64 = buf.Length;
            await ctx.Response.OutputStream.WriteAsync(buf, 0, buf.Length);
            ctx.Response.Close();
            listener.Stop();

            if (!string.IsNullOrEmpty(email))
            {
                File.WriteAllText("user.txt", email);
                isRegistered = true;
                RegStatusText.Text = $"Аккаунт: {email}";
            }
        }

        private void ExitButton_Click(object sender, RoutedEventArgs e) => Application.Current.Shutdown();
    }
}
