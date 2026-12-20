using System.IO;
using System.Windows;
using Microsoft.Win32;
using Party.Core;
using Party.Studio.Capture;
using Party.Studio.Controls;
using Party.Studio.Stage;

namespace Party.Studio;

internal partial class MainWindow
{
    private bool loadingPhoto;

    private async void ChooseMedia(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "手の写った写真・動画を開く",
            Filter = "写真・動画|*.jpg;*.jpeg;*.png;*.mp4|JPEG・PNG 画像|*.jpg;*.jpeg;*.png|MP4 動画|*.mp4",
            AddToRecent = false,
        };
        if (dialog.ShowDialog(this) == true)
            await LoadMediaAsync(dialog.FileName);
    }

    private void OverMedia(object sender, DragEventArgs e)
    {
        e.Effects = capture is null && !loadingPhoto && e.Data.GetDataPresent(DataFormats.FileDrop)
            ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void DropMedia(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: 1 } files)
            await LoadMediaAsync(files[0]);
        else
            Notify("JPEG・PNG・MP4 を 1 ファイルずつドロップしてください");
    }

    internal async Task LoadMediaAsync(string path)
    {
        if (loadingPhoto || closing || capture is not null)
            return;
        if (string.Equals(Path.GetExtension(path), ".mp4", StringComparison.OrdinalIgnoreCase))
        {
            new ClipWindow(path, profile, scene.ReducedMotion) { Owner = this }.ShowDialog();
            return;
        }
        loadingPhoto = true;
        UpdateCameraControls();
        var token = lifetime.Token;
        try
        {
            var photo = await Task.Run(() => Photo.ReadAsync(path, token), token);
            if (closing)
                return;
            audition.Stop();
            scene.Rehearsal = null;
            scene.Sample = null;
            scene.Photo = photo;
            if (photo.Pose != Gesture.None)
            {
                pads[photo.Pose].IsChecked = true;
                Play(photo.Pose, rehearsal: true, quiet: true);
                StatusDetail.Text = $"写真で「{photo.Pose.Name()}」を認識しました";
            }
            else
            {
                StatusDetail.Text = photo.Hands.Count == 0
                    ? "手が見つかりません。手首まで写った写真を選んでください。"
                    : "ポーズを判定できません。手の骨格を表示して確認できます。";
            }
            Redraw();
        }
        catch (OperationCanceledException) when (closing)
        {
            // The owner no longer needs the result.
        }
        catch (InvalidDataException)
        {
            Notify("この PC の JPEG・PNG を選んでください（32 MB・4000 万画素・長辺 10000 px まで）。");
        }
        catch (Exception) when (!closing)
        {
            Notify("写真を読み込めませんでした。ファイルの形式とアクセス権を確認してください。");
        }
        catch (Exception) when (closing)
        {
            // Decoder shutdown can also surface a WinRT error.
        }
        finally
        {
            loadingPhoto = false;
            if (!closing)
                UpdateCameraControls();
        }
    }

    private void RemovePhoto(object sender, RoutedEventArgs e)
    {
        audition.Stop();
        scene.Photo = null;
        scene.Rehearsal = null;
        scene.Sample = Art.Sample(Editor.Selected);
        StatusDetail.Text = "カメラなしでも演出を試せます";
        UpdateCameraControls();
        Redraw();
    }
}
