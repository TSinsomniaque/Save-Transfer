using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SaveTransfer
{
    public partial class MainWindow : Window
    {
        private List<SaveLocation> _saves = new List<SaveLocation>();
        private readonly List<SaveLocation> _manual = new List<SaveLocation>();   // picked or dropped by the player
        private bool _busy;
        private bool _ready;
        private bool _refreshing;
        private bool _firstRefresh = true;
        private DateTime _lastRefresh = DateTime.MinValue;
        private CancellationTokenSource _deepCancel;
        private readonly CancellationTokenSource _closing = new CancellationTokenSource();
        private bool _commuLoaded;

        public MainWindow()
        {
            InitializeComponent();
            BackupsPathText.Text = SaveService.BackupsDir;
            LoadKofiFace();
            Loaded += async (_, __) =>
            {
                await RefreshAsync();
                if (SaveFinder.DeepSearchIsStale()) await DeepSearchAsync(automatic: true);
            };
            // Back in the window after starting a runner or copying a save by hand: look again.
            Activated += async (_, __) =>
            {
                if (_busy || _refreshing || FromBox.IsDropDownOpen || ToBox.IsDropDownOpen) return;
                if ((DateTime.Now - _lastRefresh).TotalSeconds < 4) return;
                await RefreshAsync(quiet: true);
            };
            Closed += (_, __) => { _deepCancel?.Cancel(); _closing.Cancel(); };
        }

        // ---------- Window ----------

        private void TitleBar_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        }

        private const string KofiUrl = "https://ko-fi.com/laminutecafe";

        private void Kofi_Click(object sender, RoutedEventArgs e)
        {
            try { Process.Start(new ProcessStartInfo(KofiUrl) { UseShellExecute = true }); }
            catch (Exception ex) { SetStatus("Impossible d'ouvrir Ko-fi : " + ex.Message, "error"); }
        }

        /// <summary>The face in the Ko-fi cup: Assets\kofi-face.png when it is there, else a coffee-coloured circle.</summary>
        private void LoadKofiFace()
        {
            try
            {
                var info = Application.GetResourceStream(new Uri("pack://application:,,,/SaveTransfer;component/Assets/kofi-face.png"));
                if (info == null) return;
                var image = new System.Windows.Media.Imaging.BitmapImage();
                image.BeginInit();
                image.StreamSource = info.Stream;
                image.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                image.EndInit();
                KofiFace.Fill = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
            }
            catch (IOException) { /* no photo yet */ }
        }

        private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
        private void Close_Click(object sender, RoutedEventArgs e) => Close();

        private void Tab_Checked(object sender, RoutedEventArgs e)
        {
            if (PageTransfer == null) return;
            PageTransfer.Visibility = TabTransfer.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            PageCommu.Visibility = TabCommu.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            if (TabCommu.IsChecked == true && !_commuLoaded) LoadCommunity();
            PageBackups.Visibility = TabBackups.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            PageInfo.Visibility = TabInfo.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            if (TabBackups.IsChecked == true) RefreshBackups();
        }

        // ---------- Finding the saves ----------

        private async Task RefreshAsync(bool quiet = false)
        {
            if (_refreshing) return;
            _refreshing = true;
            try
            {
                if (!quiet) SetStatus("Recherche des saves…", null);
                var fromPath = (FromBox.SelectedItem as SaveLocation)?.Path;
                var toPath = (ToBox.SelectedItem as SaveLocation)?.Path;

                var found = await Task.Run(() => SaveFinder.Find());
                foreach (var manual in _manual)
                {
                    var exists = manual.Kind == SaveKind.Zip ? File.Exists(manual.Path) : Directory.Exists(manual.Path);
                    if (exists && !found.Any(f => SamePath(f.Path, manual.Path)))
                        found.Add(SaveService.Describe(manual.Path, manual.Name, manual.Kind));
                }
                ShowSaves(found, fromPath, toPath);
                _lastRefresh = DateTime.Now;

                if (_firstRefresh) AutoPick();
                _firstRefresh = false;

                if (quiet) return;
                var runners = _saves.Count(s => s.Kind == SaveKind.Runner);
                var others = _saves.Count - runners;
                if (_saves.Count == 0)
                    SetStatus("Aucune save trouvée. Lance un runner une fois, ou glisse ta save ici.", "warn");
                else if (_ready)
                    SetStatus("Prêt à transférer", "ok");
                else
                    SetStatus(Plural(runners, "runner trouvé", "runners trouvés") + (others > 0 ? " et " + Plural(others, "autre save", "autres saves") : "") + ".", null);
            }
            catch (Exception ex)
            {
                SetStatus("La recherche a échoué : " + ex.Message, "error");
            }
            finally
            {
                _refreshing = false;
            }
        }

        private void ShowSaves(List<SaveLocation> found, string fromPath, string toPath)
        {
            _saves = found;
            FromBox.ItemsSource = _saves;
            ToBox.ItemsSource = _saves.Where(s => s.CanBeDestination || s.Kind == SaveKind.Installation).ToList();
            FromBox.SelectedItem = _saves.FirstOrDefault(s => SamePath(s.Path, fromPath));
            ToBox.SelectedItem = ((IEnumerable<SaveLocation>)ToBox.ItemsSource).FirstOrDefault(s => SamePath(s.Path, toPath));

            // COMMU: install into the same runner as before, else the most recently played one.
            var commuPath = (CommuTargetBox.SelectedItem as SaveLocation)?.Path;
            var runners = _saves.Where(s => s.CanBeDestination).ToList();
            CommuTargetBox.ItemsSource = runners;
            CommuTargetBox.SelectedItem = runners.FirstOrDefault(s => SamePath(s.Path, commuPath)) ?? runners.FirstOrDefault();
            UpdateButtons();
        }

        /// <summary>First start: the most recent save as the source; the other runner as the destination when there are only two.</summary>
        private void AutoPick()
        {
            if (FromBox.SelectedItem == null)
                FromBox.SelectedItem = _saves.Where(s => s.HasSlots).OrderByDescending(s => s.Summary.SavedAt).FirstOrDefault();
            var from = FromBox.SelectedItem as SaveLocation;
            var targets = ((IEnumerable<SaveLocation>)ToBox.ItemsSource).Where(s => s.CanBeDestination && (from == null || !SamePath(s.Path, from.Path))).ToList();
            if (ToBox.SelectedItem == null && targets.Count == 1) ToBox.SelectedItem = targets[0];
        }

        private async void Refresh_Click(object sender, RoutedEventArgs e)
        {
            if (!_busy)
            {
                await RefreshAsync();
                if (_deepCancel == null) await DeepSearchAsync(automatic: true);
            }
        }

        private async void DeepSearch_Click(object sender, RoutedEventArgs e)
        {
            if (_deepCancel != null) { _deepCancel.Cancel(); return; }
            await DeepSearchAsync(automatic: false);
        }

        /// <summary>Walks every local drive in the background; the window stays usable.</summary>
        private async Task DeepSearchAsync(bool automatic)
        {
            if (_deepCancel != null) return;
            _deepCancel = new CancellationTokenSource();
            var token = _deepCancel.Token;
            DeepSearchButton.Content = "■  Arrêter la recherche";
            var before = _saves.Select(s => s.Path).ToList();
            try
            {
                SetStatus(automatic ? "Je fouille tous tes disques pour trouver les autres saves…" : "Recherche approfondie sur tous tes disques…", null);
                await Task.Run(() => SaveFinder.DeepSearch(token, seen =>
                    Dispatcher.BeginInvoke(new Action(() => { if (!token.IsCancellationRequested) SetStatus("Recherche approfondie… " + seen.ToString("N0") + " dossiers fouillés", null); }))), token);
                await RefreshAsync(quiet: true);
                var added = _saves.Count(s => !before.Any(b => SamePath(b, s.Path)));
                SetStatus(added > 0 ? "Recherche terminée : " + Plural(added, "nouvelle save trouvée", "nouvelles saves trouvées") + "."
                                    : "Recherche terminée : aucune autre save sur tes disques.", added > 0 ? "ok" : null);
            }
            catch (OperationCanceledException)
            {
                if (IsLoaded) SetStatus("Recherche approfondie arrêtée.", null);
            }
            catch (Exception ex)
            {
                SetStatus("La recherche approfondie a échoué : " + ex.Message, "error");
            }
            finally
            {
                _deepCancel = null;
                if (IsLoaded) DeepSearchButton.Content = "🔍  Recherche approfondie";
            }
        }

        // ---------- Picking ----------

        private void Selection_Changed(object sender, SelectionChangedEventArgs e)
        {
            UpdateButtons();
            if (!_busy && _ready && !_refreshing) SetStatus("Prêt à transférer", "ok");
        }

        private void Swap_Click(object sender, RoutedEventArgs e)
        {
            var from = FromBox.SelectedItem as SaveLocation;
            var to = ToBox.SelectedItem as SaveLocation;
            if (from != null && !from.CanBeDestination)
            {
                SetStatus("« " + from.Name + " » ne peut pas recevoir de save : c'est un zip ou une copie.", "warn");
                return;
            }
            FromBox.SelectedItem = to == null ? null : _saves.FirstOrDefault(s => SamePath(s.Path, to.Path));
            ToBox.SelectedItem = from == null ? null : ((IEnumerable<SaveLocation>)ToBox.ItemsSource).FirstOrDefault(s => SamePath(s.Path, from.Path));
        }

        private void Browse_Click(object sender, RoutedEventArgs e)
        {
            var isFrom = (string)((Button)sender).Tag == "from";
            using (var dialog = new System.Windows.Forms.FolderBrowserDialog())
            {
                dialog.Description = "Choisis le dossier « saves » du runner (ou le dossier du runner).";
                dialog.SelectedPath = SaveService.LocalAppData;
                dialog.ShowNewFolderButton = false;
                if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                AddPicked(dialog.SelectedPath, isFrom);
            }
        }

        /// <summary>A folder or a zip chosen by hand or dropped on the window.</summary>
        private void AddPicked(string path, bool asSource)
        {
            SaveLocation loc;
            if (File.Exists(path) && path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                if (!asSource) { SetStatus("Un zip ne peut être qu'une save de départ.", "warn"); return; }
                loc = _saves.FirstOrDefault(s => SamePath(s.Path, path))
                      ?? SaveService.Describe(path, "Zip · " + Path.GetFileNameWithoutExtension(path), SaveKind.Zip);
                if (loc.Summary.HasProgramFiles)
                {
                    NeonDialog.Show(this, "Zip refusé", "Ce zip contient un programme (.exe, .dll, script…). Une save n'en contient jamais : il est refusé par sécurité.", "OK");
                    return;
                }
                if (!loc.Summary.HasGameFiles)
                {
                    NeonDialog.Show(this, "Pas de save dans ce zip", "Ce zip ne contient pas de save du jeu.", "OK");
                    return;
                }
            }
            else
            {
                var saves = SaveService.ResolvePicked(path);
                if (saves == null)
                {
                    NeonDialog.Show(this, "Précise le dossier",
                        "Recherche incomplète, aucune save ou plusieurs profils possibles.\n\nChoisis le dossier « saves » du runner, en général :\n…\\data\\<ID du jeu>\\saves\n\nTu peux aussi glisser un zip de save sur la fenêtre.",
                        "OK");
                    return;
                }
                loc = _saves.FirstOrDefault(s => SamePath(s.Path, saves))
                      ?? SaveService.Describe(saves, "Dossier choisi · " + RunnerName(saves), SaveKind.Runner);
                path = saves;
            }

            if (!_saves.Contains(loc))
            {
                loc.Manual = true;
                _manual.Add(loc);
                var keepFrom = (FromBox.SelectedItem as SaveLocation)?.Path;
                var keepTo = (ToBox.SelectedItem as SaveLocation)?.Path;
                ShowSaves(_saves.Concat(new[] { loc }).ToList(), keepFrom, keepTo);
            }
            if (asSource) FromBox.SelectedItem = loc;
            else if (loc.CanBeDestination) ToBox.SelectedItem = loc;
            else SetStatus("« " + loc.Name + " » ne peut pas recevoir de save.", "warn");
        }

        // Drag a saves folder, a runner folder or a save zip onto the window: it becomes the source.
        private void Window_DragOver(object sender, DragEventArgs e)
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            DropHint.Visibility = e.Effects == DragDropEffects.Copy ? Visibility.Visible : Visibility.Collapsed;
            e.Handled = true;
        }

        private void Window_DragLeave(object sender, DragEventArgs e) => DropHint.Visibility = Visibility.Collapsed;

        private void Window_Drop(object sender, DragEventArgs e)
        {
            DropHint.Visibility = Visibility.Collapsed;
            if (_busy || !(e.Data.GetData(DataFormats.FileDrop) is string[] paths) || paths.Length == 0) return;
            TabTransfer.IsChecked = true;
            AddPicked(paths[0], asSource: true);
        }

        /// <summary>The runner folder above data\TITLE_ID\saves, used as a readable name.</summary>
        private static string RunnerName(string saves)
        {
            var title = Directory.GetParent(saves);
            var data = title?.Parent;
            var root = data != null && string.Equals(data.Name, "data", StringComparison.OrdinalIgnoreCase) ? data.Parent : data;
            return root?.Name ?? saves;
        }

        private void UpdateButtons()
        {
            var from = FromBox.SelectedItem as SaveLocation;
            var to = ToBox.SelectedItem as SaveLocation;
            // The button stays lit (as in the design); a click without two saves explains what is missing.
            TransferButton.IsEnabled = !_busy;
            _ready = from != null && from.Kind != SaveKind.Installation && to != null && to.CanBeDestination && !SamePath(from.Path, to.Path);
        }

        // ---------- Transfer ----------

        private async void Transfer_Click(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            await ConfirmAndTransferAsync(FromBox.SelectedItem as SaveLocation, ToBox.SelectedItem as SaveLocation);
        }

        /// <summary>Checks, shows both saves and the warnings, then backs up and transfers. False when cancelled or failed.</summary>
        private async Task<bool> ConfirmAndTransferAsync(SaveLocation from, SaveLocation to)
        {
            var problem = SaveService.Problem(from, to);
            if (problem != null) { SetStatus(problem, "error"); return false; }

            var warnings = new List<string>();
            if (from.TitleId.Length > 0 && to.TitleId.Length > 0 && !string.Equals(from.TitleId, to.TitleId, StringComparison.OrdinalIgnoreCase))
                warnings.Add("Les deux saves n'ont pas le même ID de jeu (" + from.TitleId + " → " + to.TitleId + "). Vérifie que c'est bien le même jeu.");
            if (to.HasSlots && from.HasSlots && to.Summary.Progress > from.Summary.Progress + 0.0005)
                warnings.Add("La save d'arrivée est plus avancée (" + SaveReader.FormatProgress(to.Summary.Progress) + " contre "
                             + SaveReader.FormatProgress(from.Summary.Progress) + "). Tu vas perdre de la progression sur « " + to.Name + " ».");
            if (to.HasSlots && from.HasSlots && to.Summary.SavedAt > from.Summary.SavedAt)
                warnings.Add("La save d'arrivée est plus récente que celle de départ.");

            var message = "« " + from.Name + " »\n" + from.Detail + "\n\nva remplacer\n\n« " + to.Name + " »\n" + to.Detail + "\n\n"
                          + "Une copie de secours de « " + to.Name + " » sera faite avant. Tu pourras la restaurer dans l'onglet Backups."
                          + (warnings.Count > 0 ? "\n\n⚠ " + string.Join("\n⚠ ", warnings) : "");
            if (!NeonDialog.Show(this, "Transférer la save ?", message, "TRANSFÉRER", "Annuler")) return false;

            SetBusy(true);
            try
            {
                var backup = await Task.Run(() => SaveService.Transfer(from, to, s => Dispatcher.Invoke(() => SetStatus(s, null))));
                await RefreshAsync(quiet: true);
                SetStatus("Save installée dans « " + to.Name + " »." + (backup != null ? " Copie de secours faite." : ""), "ok");
                return true;
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message, "error");
                return false;
            }
            finally
            {
                SetBusy(false);
            }
        }

        // ---------- COMMU page ----------

        private async void LoadCommunity()
        {
            _commuLoaded = true;
            CommuEmpty.Text = "Chargement de la liste…";
            CommuEmpty.Visibility = Visibility.Visible;
            var list = await Task.Run(() => CommunityService.Catalog());
            CommuList.ItemsSource = list;
            CommuEmpty.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            CommuEmpty.Text = "Pas de connexion : la liste n'a pas pu être chargée.";
            CommuList_Changed(null, null);
        }

        private void CommuList_Changed(object sender, SelectionChangedEventArgs e)
        {
            var save = CommuList.SelectedItem as CommunitySave;
            CommuButton.Content = save != null && !save.IsDirect ? "OUVRIR LA PAGE" : "INSTALLER";
        }

        private void CommuList_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (CommuList.SelectedItem != null) CommuButton_Click(sender, e);
        }

        private async void CommuButton_Click(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            if (!(CommuList.SelectedItem is CommunitySave save)) { SetStatus("Choisis une save dans la liste.", "warn"); return; }

            if (!save.IsDirect)
            {
                try
                {
                    Process.Start(new ProcessStartInfo(save.Url) { UseShellExecute = true });
                    SetStatus("Page ouverte : télécharge le zip, puis glisse-le sur cette fenêtre.", null);
                }
                catch (Exception ex) { SetStatus("Impossible d'ouvrir la page : " + ex.Message, "error"); }
                return;
            }

            var target = CommuTargetBox.SelectedItem as SaveLocation;
            if (target == null) { SetStatus("Choisis le runner où installer la save.", "warn"); return; }

            SetBusy(true);
            SaveLocation zip;
            try
            {
                zip = await Task.Run(() => CommunityService.Fetch(save, s => Dispatcher.Invoke(() => SetStatus(s, null)), _closing.Token));
            }
            catch (Exception ex)
            {
                SetStatus(ex is System.Net.WebException ? "Téléchargement impossible : vérifie ta connexion." : ex.Message, "error");
                return;
            }
            finally
            {
                SetBusy(false);
            }
            await ConfirmAndTransferAsync(zip, target);
        }

        // ---------- Backups page ----------

        private void RefreshBackups()
        {
            var list = SaveService.Backups();
            BackupList.ItemsSource = list;
            NoBackups.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            BackupList_Changed(null, null);
        }

        private void BackupList_Changed(object sender, SelectionChangedEventArgs e)
        {
            var selected = BackupList.SelectedItem != null;
            RestoreButton.IsEnabled = selected && !_busy;
            DeleteButton.IsEnabled = selected && !_busy;
        }

        private async void Restore_Click(object sender, RoutedEventArgs e)
        {
            if (_busy || !(BackupList.SelectedItem is BackupEntry entry)) return;
            var message = "La save sera remise comme elle était le " + entry.Date.ToString("dd/MM/yyyy à HH:mm") + ", dans :\n"
                          + entry.Target + "\n\nLa save actuelle de ce dossier est d'abord mise en copie de secours.";
            if (!NeonDialog.Show(this, "Restaurer « " + entry.Name + " » ?", message, "RESTAURER", "Annuler")) return;

            SetBusy(true);
            try
            {
                await Task.Run(() => SaveService.Restore(entry, s => Dispatcher.Invoke(() => SetStatus(s, null))));
                SetStatus("Save restaurée dans « " + entry.Name + " ».", "ok");
                await RefreshAsync(quiet: true);
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message, "error");
            }
            finally
            {
                SetBusy(false);
                RefreshBackups();
            }
        }

        private void DeleteBackup_Click(object sender, RoutedEventArgs e)
        {
            if (_busy || !(BackupList.SelectedItem is BackupEntry entry)) return;
            if (!NeonDialog.Show(this, "Supprimer cette copie ?",
                    "« " + entry.Title + " » sera supprimée pour de bon. Tu ne pourras plus la restaurer.", "SUPPRIMER", "Annuler"))
                return;
            try
            {
                SaveService.DeleteBackup(entry);
                SetStatus("Copie de secours supprimée.", null);
            }
            catch (Exception ex)
            {
                SetStatus("Impossible de supprimer : " + ex.Message, "error");
            }
            RefreshBackups();
        }

        private void OpenBackups_Click(object sender, RoutedEventArgs e)
        {
            Directory.CreateDirectory(SaveService.BackupsDir);
            Process.Start("explorer.exe", "\"" + SaveService.BackupsDir + "\"");
        }

        // ---------- Helpers ----------

        private void SetBusy(bool busy)
        {
            _busy = busy;
            Cursor = busy ? Cursors.Wait : null;
            UpdateButtons();
            BackupList_Changed(null, null);
            if (CommuButton != null) CommuButton.IsEnabled = !busy;
        }

        private void SetStatus(string text, string kind)
        {
            StatusText.Text = text;
            var brush = (Brush)FindResource(kind == "ok" ? "OkBrush" : kind == "error" ? "ErrorBrush" : kind == "warn" ? "WarnBrush" : "TextDimBrush");
            StatusDot.Fill = brush;
            if (StatusDot.Effect is System.Windows.Media.Effects.DropShadowEffect glow && brush is SolidColorBrush solid)
                glow.Color = solid.Color;
            StatusText.Foreground = kind == null || kind == "ok" ? (Brush)FindResource("TextBrush") : brush;
        }

        private static string Plural(int n, string one, string many) => n + " " + (n > 1 ? many : one);

        private static bool SamePath(string a, string b) =>
            a != null && b != null && string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
    }
}
