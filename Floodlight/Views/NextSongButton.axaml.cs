using Avalonia;
using Avalonia.Controls;
using Floodlight.Core.Resources;
using Floodlight.Services;

namespace Floodlight.Views;

/// <summary>Small note that goes on to the next song. Only there if there is music.</summary>
public partial class NextSongButton : UserControl
{
    public NextSongButton()
    {
        InitializeComponent();
        Next.Click += (_, _) => SoundPlayer.NextSong();
        ToolTip.AddToolTipOpeningHandler(Next, (_, _) => ToolTip.SetTip(Next, GetTip()));
    }

    private static string GetTip() =>
        Tr.T("Next song") + (SoundPlayer.SongTitle is { Length: > 0 } title ? "\n" + Tr.F($"Now: {title}") : "");

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        SoundPlayer.MusicSwitched += Update;
        Update();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        SoundPlayer.MusicSwitched -= Update;
        base.OnDetachedFromVisualTree(e);
    }

    private void Update() => IsVisible = SoundPlayer.HasMusic;
}
