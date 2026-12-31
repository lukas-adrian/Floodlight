using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Media;
using Floodlight.Core.Models;
using Floodlight.ViewModels;
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using Avalonia.Media.Imaging;
using Floodlight.Core.Services;
using Floodlight.Services;
using Path = Avalonia.Controls.Shapes.Path;

namespace Floodlight.Controls;

public class PitchCanvas : Canvas
{
    // --- FIX: Rename FormationSlotsProperty to ItemsSourceProperty for standard binding ---
    public static readonly StyledProperty<IEnumerable<PlayerCardViewModel>> ItemsSourceProperty =
        AvaloniaProperty.Register<PitchCanvas, IEnumerable<PlayerCardViewModel>>(nameof(ItemsSource));

    public IEnumerable<PlayerCardViewModel> ItemsSource
    {
        get => GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    public static readonly StyledProperty<IDataTemplate> ItemTemplateProperty =
        AvaloniaProperty.Register<PitchCanvas, IDataTemplate>(nameof(ItemTemplate));
    
    public static readonly StyledProperty<TacticalZone?> HoverZoneProperty =
        AvaloniaProperty.Register<PitchCanvas, TacticalZone?>(nameof(HoverZone));
    
    public TacticalZone? HoverZone
    {
        get => GetValue(HoverZoneProperty);
        set => SetValue(HoverZoneProperty, value);
    }


    public IDataTemplate ItemTemplate
    {
        get => GetValue(ItemTemplateProperty);
        set => SetValue(ItemTemplateProperty, value);
    }

    public static readonly StyledProperty<bool> ShowFormationSlotsProperty =
        AvaloniaProperty.Register<PitchCanvas, bool>(nameof(ShowFormationSlots));

    public bool ShowFormationSlots
    {
        get => GetValue(ShowFormationSlotsProperty);
        set => SetValue(ShowFormationSlotsProperty, value);
    }

    public PitchCanvas()
    {
        this.Background = Brushes.Transparent;
        
            
        // if (File.Exists(PathService.PitchGrassPath))
        // {
        //     using var bmp = new Bitmap(PathService.PitchGrassPath);
        //     _imageRatio = bmp.Size.Width / bmp.Size.Height;
        //     Height = 800 / _imageRatio;
        // }
    }
    
    
    private Rectangle? _hoverRect;

    static PitchCanvas()
    {
        var properties = new AvaloniaProperty[]
        {
            ItemsSourceProperty, 
            ShowFormationSlotsProperty,
            ItemTemplateProperty,
        };
        foreach (var prop in properties)
        {
            prop.Changed.AddClassHandler<PitchCanvas>((x, e) => x.RenderFormation());
        }
        
        HoverZoneProperty.Changed.AddClassHandler<PitchCanvas>((x, e) => x.UpdateHoverZoneVisual());
        
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ItemsSourceProperty)
        {
            if (change.OldValue is IEnumerable<PlayerCardViewModel> oldCards)
            {
                foreach (var card in oldCards) card.PropertyChanged -= OnPlayerCardPropertyChanged;
            }

            if (change.OldValue is INotifyCollectionChanged old) old.CollectionChanged -= OnCollectionChanged;

            if (change.NewValue is IEnumerable<PlayerCardViewModel> newCards)
            {
                foreach (var card in newCards) card.PropertyChanged += OnPlayerCardPropertyChanged;
            }

            if (change.NewValue is INotifyCollectionChanged n) n.CollectionChanged += OnCollectionChanged;
        }
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems != null)
        {
            foreach (PlayerCardViewModel card in e.OldItems) card.PropertyChanged -= OnPlayerCardPropertyChanged;
        }

        if (e.NewItems != null)
        {
            foreach (PlayerCardViewModel card in e.NewItems) card.PropertyChanged += OnPlayerCardPropertyChanged;
        }

        RenderFormation();
    }

    private void OnPlayerCardPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PlayerCardViewModel.Position))
        {
            RenderFormation();
        }
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        RenderFormation();
        UpdateHoverZoneVisual();
    }
    
   
    private Thickness _currentPitchBounds = new Thickness(0);
    
    public Thickness GetCurrentPitchBounds() => _currentPitchBounds;
    
    // Size of the picture the positions were made for. Every other picture is fitted to it, so the positions never change
    private const double _imageRatio = 1150.0 / 1280.0;
    public double ImageRatio => _imageRatio;
    
    private void RenderFormation()
    {
        Children.Clear();
        _hoverRect = null;
        
        double leftOff, topOff, rightOff, bottomOff;
        if (StyleService.GetBitmap(StyleService.PitchGrassPath) is { } picture)
        {
            AddPicture(picture, StyleService.PitchArea);

            // Hier kommen deine Bild-spezifischen Offsets (Beispiel für die Tafel)
            leftOff = 0.05;   // 5% vom Rand
            topOff = 0.04; 
            rightOff = 0.05; 
            bottomOff = 0.04;
        }
        else
        {
            Children.Add(new Rectangle
            {
                Width = Bounds.Width,
                Height = Bounds.Height,
                Fill = new SolidColorBrush(Color.Parse("#1C4225"))
            });
            leftOff = topOff = rightOff = bottomOff = 0.0;
        }
        _currentPitchBounds = new Thickness(leftOff, topOff, rightOff, bottomOff);
        
        if (ShowFormationSlots)
        {
            DrawZoneVisuals();
        }
        
        if (ItemsSource != null)
        {
            var topLevel = TopLevel.GetTopLevel(this);
            foreach (var cardVM in ItemsSource)
            {
               
                if (ItemTemplate == null) continue;
                var playerBox = ItemTemplate.Build(cardVM);
                if (playerBox == null) continue;
                playerBox.DataContext = cardVM;
    
                // 1. Hole dir die Pixel-Position direkt über die neue ToPixel-Funktion
                // Wir nutzen cardVM.Position.X/Y (0.0 - 1.0)
                Point pixelPos = ToPixel(cardVM.Position.X, cardVM.Position.Y);
    
                // 2. Größe messen (130x60 oder 160x60)
                playerBox.Measure(Size.Infinity);
                double boxWidth = playerBox.DesiredSize.Width;
                double boxHeight = playerBox.DesiredSize.Height;

                // 3. Zentrierung berechnen (Pixel-Punkt minus halbe Breite/Höhe)
                double finalX = pixelPos.X - (boxWidth / 2);
                double finalY = pixelPos.Y - (boxHeight / 2);

                // 4. Position setzen
                SetLeft(playerBox, finalX);
                SetTop(playerBox, finalY);
    
                // Der Rest bleibt gleich (LayoutUpdated für ScreenBounds)
                playerBox.LayoutUpdated += (s, e) =>
                {
                    if (topLevel != null && playerBox.Bounds.Width > 0)
                    {
                        var absolutePos = playerBox.TranslatePoint(new Point(0, 0), topLevel);
                        if (absolutePos.HasValue)
                        {
                            cardVM.ScreenBounds = new Rect(
                                absolutePos.Value.X,
                                absolutePos.Value.Y,
                                playerBox.Bounds.Width,
                                playerBox.Bounds.Height
                            );
                        }
                    }
                };

                Children.Add(playerBox);
            }
        }
        
        UpdateHoverZoneVisual();
    }
    

    /// <summary>Puts the picture so that its pitch lies exactly on the pitch of the positions.</summary>
    private void AddPicture(Bitmap picture, PitchArea area)
    {
        if (Bounds.Width <= 0 || Bounds.Height <= 0) return;
        Point topLeft = ToPixel(0, 0), bottomRight = ToPixel(1, 1);
        double width = (bottomRight.X - topLeft.X) / (1 - area.Left - area.Right);
        double height = (bottomRight.Y - topLeft.Y) / (1 - area.Top - area.Bottom);

        var image = new Image { Width = width, Height = height, Source = picture, Stretch = Stretch.Fill, UseLayoutRounding = false };
        SetLeft(image, topLeft.X - width * area.Left);
        SetTop(image, topLeft.Y - height * area.Top);
        // A wide edge of the picture must not cover the panels next to the pitch
        Children.Add(new Canvas { Width = Bounds.Width, Height = Bounds.Height, ClipToBounds = true, IsHitTestVisible = false, Children = { image } });
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        StyleService.StyleChanged += OnStyleChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        StyleService.StyleChanged -= OnStyleChanged;
    }

    private void OnStyleChanged(object? sender, EventArgs e) => RenderFormation();

    internal Point ToPixel(double normX, double normY)
    {
        //Debug.WriteLine($"ToPixel - Bounds: {Bounds.Width} x {Bounds.Height}");
        //Debug.WriteLine($"ToPixel - normX: {normX}, normY: {normY}");
        
        // 1. Das Echte Bild-Verhältnis nutzen (z.B. 0.7 statt 0.5)
        double targetRatio = _imageRatio;
        double currentRatio = Bounds.Width / Bounds.Height;

        double actualPitchWidth, actualPitchHeight;

        // 2. Berechnung der ECHTEN Grafik-Größe (Letterboxing)
        if (currentRatio > targetRatio)
        {
            actualPitchHeight = Bounds.Height;
            actualPitchWidth = Bounds.Height * targetRatio;
        }
        else
        {
            actualPitchWidth = Bounds.Width;
            actualPitchHeight = Bounds.Width / targetRatio;
        }

        // 3. Jetzt ziehen wir vom ECHTEN Bild die Offsets (Holz) und die Margins (Linien) ab
        double totalMarginX = PitchConstants.LeftOffset + PitchConstants.RightOffset + (PitchConstants.SidelineMarginX * 2);
        double totalMarginY = PitchConstants.TopOffset + PitchConstants.BottomOffset + (PitchConstants.SidelineMarginY * 2);

        double greenWidth = actualPitchWidth * (1.0 - totalMarginX);
        double greenHeight = actualPitchHeight * (1.0 - totalMarginY);

        // 4. Startpunkt berechnen (zentriert im Control + Offsets + Margins)
        double startX = (Bounds.Width - actualPitchWidth) / 2.0 
                        + (actualPitchWidth * (PitchConstants.LeftOffset + PitchConstants.SidelineMarginX));
        double startY = (Bounds.Height - actualPitchHeight) / 2.0 
                        + (actualPitchHeight * (PitchConstants.TopOffset + PitchConstants.SidelineMarginY));

        // Debug.WriteLine($"actualPitchWidth: {actualPitchWidth}");
        // Debug.WriteLine($"totalMarginX: {totalMarginX}");
        // Debug.WriteLine($"greenWidth: {greenWidth}");
        
        return new Point(startX + (normX * greenWidth), startY + (normY * greenHeight));
    }

    
    private void UpdateHoverZoneVisual()
    {
        if (ShowFormationSlots || !HoverZone.HasValue)
        {
            if (_hoverRect != null)
            {
                Children.Remove(_hoverRect);
                _hoverRect = null;
            }
            return;
        }

        if (!TacticalZoneConstants.Zones.TryGetValue(HoverZone.Value, out var zoneRect))
            return;

        _hoverRect ??= new Rectangle
        {
            IsHitTestVisible = false,
            Stroke = new SolidColorBrush(Colors.Yellow, 0.9),
            StrokeThickness = 2
        };
        //
         _hoverRect.Fill = GetZoneColor(HoverZone.Value);
    
        var topLeft = ToPixel (zoneRect.X / PitchConstants.LogicalWidth, 
            zoneRect.Y / PitchConstants.LogicalHeight);
        var bottomRight = ToPixel ((zoneRect.X + zoneRect.Width) / PitchConstants.LogicalWidth, 
            (zoneRect.Y + zoneRect.Height) / PitchConstants.LogicalHeight);

        _hoverRect.Width = bottomRight.X - topLeft.X;
        _hoverRect.Height = bottomRight.Y - topLeft.Y;

        SetLeft(_hoverRect, topLeft.X);
        SetTop(_hoverRect, topLeft.Y);
        
        if (!Children.Contains(_hoverRect))
            Children.Add(_hoverRect);
        
        //Debug.WriteLine($"Zone rectangle X={topLeft.X}");
    }

    private void DrawZoneVisuals()
    {
        foreach (var zoneEntry in TacticalZoneConstants.Zones)
        {
            var zone = zoneEntry.Key;
            var zoneRect = zoneEntry.Value;

            // Wir nutzen auch hier die ToPixel-Logik für die korrekte Skalierung
            var topLeft = ToPixel(zoneRect.X / PitchConstants.LogicalWidth, 
                zoneRect.Y / PitchConstants.LogicalHeight);
        
            var bottomRight = ToPixel((zoneRect.X + zoneRect.Width) / PitchConstants.LogicalWidth, 
                (zoneRect.Y + zoneRect.Height) / PitchConstants.LogicalHeight);

            var rect = new Rectangle
            {
                Width = Math.Max(0, bottomRight.X - topLeft.X),
                Height = Math.Max(0, bottomRight.Y - topLeft.Y),
                Fill = GetZoneColor(zone),
                Stroke = new SolidColorBrush(Colors.White, 0.4),
                StrokeThickness = 1,
                IsHitTestVisible = false
            };

            SetLeft(rect, topLeft.X);
            SetTop(rect, topLeft.Y);
            Children.Add(rect);
        }
    }

    private IBrush GetZoneColor(TacticalZone zone)
    {
        var color = zone switch
        {
            TacticalZone.Goalkeeper => Colors.Gold,
            TacticalZone.LeftFullback or TacticalZone.RightFullback or TacticalZone.LeftCenterBack
                or TacticalZone.RightCenterBack => Colors.DodgerBlue,
            TacticalZone.DefensiveMidfielder or TacticalZone.CentralMidfielder or TacticalZone.LeftMidfielder
                or TacticalZone.RightMidfielder => Colors.LawnGreen,
            TacticalZone.AttackingMidfielder => Colors.Orange,
            TacticalZone.LeftWinger or TacticalZone.RightWinger or TacticalZone.Striker => Colors.Crimson,
            _ => Colors.Transparent
        };
        return new SolidColorBrush(color, 0.15);
    }

}