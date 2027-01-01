using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Floodlight.Core.Models;
using Floodlight.ViewModels;
using System.Linq;
using System.Numerics;
using System.Diagnostics;
using Avalonia.Media;
using System;
using Avalonia.Controls.Shapes;
using Avalonia.Threading;
using Floodlight.Controls;

namespace Floodlight.Views;

public partial class FormationView : UserControl
{
    private Point _dragOffset;
    private Control? _dragSource;
    private DropZone _lastDropZone;
    private Stopwatch _stopwatch = new Stopwatch();
    private Canvas? _dragAdornerViewbox;
    private ContentControl? _activeAdorner;
    
    public FormationView()
    {
        _stopwatch.Start();
        //Console.WriteLine($"[Perf] FormationView Constructor started at {_stopwatch.ElapsedMilliseconds}ms");
        InitializeComponent();
        // Otherwise the first click only closes the open list
        if (FormationButton.Flyout is Avalonia.Controls.Primitives.PopupFlyoutBase flyout) flyout.OverlayInputPassThroughElement = ContinueButton;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        //Console.WriteLine($"[Perf] FormationView OnAttachedToVisualTree at {_stopwatch.ElapsedMilliseconds}ms");
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        //Console.WriteLine($"[Perf] FormationView OnSizeChanged at {_stopwatch.ElapsedMilliseconds}ms");
        UpdateViewModelCoordinates();
    }
    
    private Point ToDesignSpace(Point screenPoint)
    {
        // Bounds.Width is now the actual window width (e.g., 1920)
        var scaleX = PitchConstants.DesignWidth / Bounds.Width;  // 1600 / 1920 = 0.833
        var scaleY = PitchConstants.DesignHeight / Bounds.Height; // 900 / 1080 = 0.833
    
        return new Point(screenPoint.X * scaleX, screenPoint.Y * scaleY);
    }

    private T? GetAreaControl<T>(DropZone dropZone) where T : Control
    {
        switch (dropZone)
        {
            case DropZone.Pitch:
                return this.FindControl<T>("PitchArea");
            case DropZone.BenchArea:
                return this.FindControl<T>("BenchArea");
            case DropZone.PlayerList:
                return this.FindControl<T>("PlayerListArea");
            default:
                return null;
        }
    }

    // Row of the first eleven under the mouse, a drop there is the same as on the card on the pitch
    private PlayerCardViewModel? _elevenTarget;

    // Row outside of the squad under the mouse, the two players change places
    private PlayerCardViewModel? _standsTarget;

    private DropZone GetDropZone(FormationViewModel vm, Point point)
    {
        _elevenTarget = GetRow(vm, ElevenList, point);
        var zone = _elevenTarget != null ? DropZone.Pitch : vm.DetermineDropZone(new Vector2((float)point.X, (float)point.Y));
        // Within the list there is nothing to change, and nobody from there can come into a running match
        _standsTarget = zone == DropZone.PlayerList && vm.DraggedItem?.Location != DropZone.PlayerList && vm is not MatchFormationViewModel
            ? GetRow(vm, PlayerListArea, point) : null;
        return zone;
    }

    private PlayerCardViewModel? GetRow(FormationViewModel vm, Control list, Point point)
    {
        var row = list.GetVisualDescendants().OfType<Border>().FirstOrDefault(b => b.Classes.Contains("PlayerRow")
            && this.TranslatePoint(point, b) is { } inside && new Rect(b.Bounds.Size).Contains(inside));
        return row?.DataContext is PlayerCardViewModel card && card != vm.DraggedItem ? card : null;
    }

    private void UpdateViewModelCoordinates()
    {
        //var sw = Stopwatch.StartNew();
        if (DataContext is not FormationViewModel vm) return;

        var playerListBorder = GetAreaControl<Border>(DropZone.PlayerList);
        var benchBorder = GetAreaControl<Border>(DropZone.BenchArea);
        var pitchControl = GetAreaControl<Controls.PitchCanvas>(DropZone.Pitch);

        if (playerListBorder != null)
        {
            var relativePoint = playerListBorder.TranslatePoint(new Point(0, 0), this);
            if (relativePoint.HasValue)
            {
                vm.PlayerListBounds = new Rect(relativePoint.Value, playerListBorder.Bounds.Size);
                //Console.WriteLine($"[Layout] PlayerList: {vm.PlayerListBounds}");
            }
        }

        if (benchBorder != null)
        {
            var relativePoint = benchBorder.TranslatePoint(new Point(0, 0), this);
            if (relativePoint.HasValue)
            {
                vm.BenchBounds = new Rect(relativePoint.Value, benchBorder.Bounds.Size);
                //Console.WriteLine($"[Layout] Bench: {vm.BenchBounds}");
            }
        }

        // if (pitchControl != null)
        // {
        //     var topLevel = TopLevel.GetTopLevel(this);
        //     if (topLevel == null) return;
        //
        //     // Get actual screen position and size using TranslatePoint to TopLevel
        //     var topLeftScreen = pitchControl.TranslatePoint(new Point(0, 0), topLevel);
        //     var bottomRightScreen = pitchControl.TranslatePoint(new Point(pitchControl.Bounds.Width, pitchControl.Bounds.Height), topLevel);
        //
        //     if (!topLeftScreen.HasValue || !bottomRightScreen.HasValue) return;
        //
        //     // These are TRUE screen pixels, regardless of Viewbox scaling
        //     float actualRenderedWidth = (float)(bottomRightScreen.Value.X - topLeftScreen.Value.X);
        //     float actualRenderedHeight = (float)(bottomRightScreen.Value.Y - topLeftScreen.Value.Y);
        //
        //     // Position relative to FormationView (for DetermineDropZone which uses e.GetPosition(this))
        //     var relativePoint = pitchControl.TranslatePoint(new Point(0, 0), this);
        //     if (!relativePoint.HasValue) return;
        //
        //     float totalWidth = actualRenderedWidth;
        //     float totalHeight = actualRenderedHeight;
        //
        //     // Letterboxing: find where the image actually renders inside the canvas
        //     float targetRatio = (float)pitchControl.ImageRatio;
        //     float currentRatio = totalWidth / totalHeight;
        //
        //     float actualPitchWidth, actualPitchHeight;
        //     if (currentRatio > targetRatio)
        //     {
        //         actualPitchHeight = totalHeight;
        //         actualPitchWidth = totalHeight * targetRatio;
        //     }
        //     else
        //     {
        //         actualPitchWidth = totalWidth;
        //         actualPitchHeight = totalWidth / targetRatio;
        //     }
        //
        //     // Offset to the white lines (no SidelineMargin since it's 0)
        //     float offsetInImageX = actualPitchWidth * (float)PitchConstants.LeftOffset;
        //     float offsetInImageY = actualPitchHeight * (float)PitchConstants.TopOffset;
        //
        //     float letterboxX = (totalWidth - actualPitchWidth) / 2f;
        //     float letterboxY = (totalHeight - actualPitchHeight) / 2f;
        //
        //     float startX = (float)relativePoint.Value.X + letterboxX + offsetInImageX;
        //     float startY = (float)relativePoint.Value.Y + letterboxY + offsetInImageY;
        //
        //     float greenWidth = actualPitchWidth * (1f - (float)(PitchConstants.LeftOffset + PitchConstants.RightOffset));
        //     float greenHeight = actualPitchHeight * (1f - (float)(PitchConstants.TopOffset + PitchConstants.BottomOffset));
        //
        //     // Debug.WriteLine($"=== PITCH CALCULATION ===");
        //     // Debug.WriteLine($"pitchControl.Bounds: {pitchControl.Bounds.Width} x {pitchControl.Bounds.Height}");
        //     // Debug.WriteLine($"relativePoint: {relativePoint}");
        //     // Debug.WriteLine($"startX: {startX}, startY: {startY}");
        //     // Debug.WriteLine($"greenWidth: {greenWidth}, greenHeight: {greenHeight}");
        //     
        //     vm.UpdateScreenCoordinates(startX, startY, greenWidth, greenHeight, (float)PitchConstants.LogicalHeight);
        // }
        
        if (pitchControl != null)
        {
            // var topLeft = pitchControl.ToPixel(0, 0);
            // var bottomRight = pitchControl.ToPixel(1, 1);
            //
            // var topLeftScreen = pitchControl.TranslatePoint(topLeft, this);
            // var bottomRightScreen = pitchControl.TranslatePoint(bottomRight, this);
            //
            // if (topLeftScreen.HasValue && bottomRightScreen.HasValue)
            // {
            //     float startX = (float)topLeftScreen.Value.X;
            //     float startY = (float)topLeftScreen.Value.Y;
            //     float greenWidth = (float)(bottomRightScreen.Value.X - topLeftScreen.Value.X);
            //     float greenHeight = (float)(bottomRightScreen.Value.Y - topLeftScreen.Value.Y);
            //
            //     Debug.WriteLine($"Calculated: startX={startX}, startY={startY}, width={greenWidth}, height={greenHeight}");
            //
            //     vm.UpdateScreenCoordinates(startX, startY, greenWidth, greenHeight, (float)PitchConstants.LogicalHeight);
            // }
            
            var topLeft = pitchControl.ToPixel(0, 0);
            var bottomRight = pitchControl.ToPixel(1, 1);

            var topLeftScreen = pitchControl.TranslatePoint(topLeft, this);
            var bottomRightScreen = pitchControl.TranslatePoint(bottomRight, this);

            if (topLeftScreen.HasValue && bottomRightScreen.HasValue)
            {
                float startX = (float)topLeftScreen.Value.X;
                float startY = (float)topLeftScreen.Value.Y;
                float greenWidth = (float)(bottomRightScreen.Value.X - topLeftScreen.Value.X);
                float greenHeight = (float)(bottomRightScreen.Value.Y - topLeftScreen.Value.Y);

                vm.UpdateScreenCoordinates(startX, startY, greenWidth, greenHeight, (float)PitchConstants.LogicalHeight);
            }
        }

        //sw.Stop();
        //Console.WriteLine($"[Perf] UpdateViewModelCoordinates took {sw.ElapsedMilliseconds}ms");
    }

    private void Picker_Opened(object? sender, EventArgs e)
    {
        if (DataContext is not FormationViewModel formation || sender is not Avalonia.Controls.Primitives.FlyoutBase flyout) return;
        formation.Picker.Chosen = flyout.Hide;
        formation.Picker.Open();
    }

    private void ElevenRow_PointerEntered(object? sender, PointerEventArgs e)
    {
        if (sender is Control { DataContext: PlayerCardViewModel card }) card.IsHighlighted = true;
    }

    private void ElevenRow_PointerExited(object? sender, PointerEventArgs e)
    {
        if (sender is Control { DataContext: PlayerCardViewModel card }) card.IsHighlighted = false;
    }

    private void Lineups_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button button && DataContext is FormationViewModel formation) PlayerMenu.Show(button, formation.GetLineupChoices(), ContinueButton);
    }

    private void PlayerBox_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(this);

        if (!(point.Properties.IsLeftButtonPressed ||
                  e.Pointer.Type == PointerType.Touch ||
                  e.Pointer.Type == PointerType.Pen))
                return;

        if (DataContext is not FormationViewModel vm || sender is not Border sourceControl) return;
        if (sourceControl.DataContext is not PlayerCardViewModel card || card.Player == null) return;

        // The view can get another view model without a size change (match pause)
        UpdateViewModelCoordinates();
        
        // Debug.WriteLine($"=== CLICKED CARD ===");
        // Debug.WriteLine($"Card: {card.Player?.ShortName}");
        // Debug.WriteLine($"Card.Location: {card.Location}");
        // Debug.WriteLine($"Card.Position: {card.Position.X}, {card.Position.Y}");
        
        // The rows of the first eleven belong to the same cards, but they are not as big
        bool isElevenRow = sourceControl.Classes.Contains("PlayerRow") && card.Location == DropZone.Pitch;
        bool isPitchCard = card.Location == DropZone.Pitch && !isElevenRow;
        _dragAdornerViewbox = this.FindControl<Canvas>("DragAdornerViewbox");
        _activeAdorner = this.FindControl<ContentControl>("DragAdorner");
        _dragSource = sourceControl;
        var pitchCanvas = this.FindControl<PitchCanvas>("PitchArea");
        //var localPoint = e.GetPosition(pitchCanvas);
        var rootPoint = e.GetPosition(this);
        
        var cardTopLeft = sourceControl.TranslatePoint(new Point(0, 0), this);
        _dragOffset = e.GetPosition(sourceControl);
        // _dragOffset = cardTopLeft.HasValue
        //     ? new Point(rootPoint.X - cardTopLeft.Value.X, rootPoint.Y - cardTopLeft.Value.Y)
        //     : e.GetPosition(sourceControl);
        var cardBottomRight = sourceControl.TranslatePoint(
            new Point(sourceControl.Bounds.Width, sourceControl.Bounds.Height), this);
        
        //var screenPos = new Vector2((float)localPoint.X, (float)localPoint.Y);
        _lastDropZone = GetDropZone(vm, rootPoint);
        vm.CurrentDropZone = _lastDropZone;

        vm.DraggedItem = card;

        if (_lastDropZone != DropZone.PlayerList)
        {
            _dragSource.Opacity = 0.0;
        }

        e.Pointer.Capture(sourceControl);
        sourceControl.PointerMoved += OnDragMove;
        sourceControl.PointerReleased += OnDragEnd;

       
        if (_activeAdorner  != null && _dragAdornerViewbox != null)
        {
            _activeAdorner.RenderTransformOrigin = RelativePoint.TopLeft;
            _activeAdorner.RenderTransform = new TransformGroup();       // Changed: null → TransformGroup()
            
            sourceControl.RenderTransformOrigin = RelativePoint.TopLeft;
            sourceControl.RenderTransform = new ScaleTransform(1, 1);
            
            _activeAdorner.Content   = vm.DraggedItem;
            _activeAdorner.IsVisible = true;
            
            var border = _activeAdorner?.GetVisualDescendants()
                .OfType<Border>()
                .FirstOrDefault();
            if (border != null)
            {
                border.RenderTransformOrigin = RelativePoint.TopLeft;
                border.RenderTransform = new TransformGroup(); 
            }

            double w, h;
            if (isPitchCard && cardTopLeft.HasValue && cardBottomRight.HasValue)
            {
                // Pitch: use true scaled size
                w = cardBottomRight.Value.X - cardTopLeft.Value.X;
                h = cardBottomRight.Value.Y - cardTopLeft.Value.Y;
                
                //var pitchControl = this.FindControl<Controls.PitchCanvas>("PitchArea");
                //var pitchCard = pitchControl?.Children.OfType<Border>().FirstOrDefault();
                //if (pitchCard != null)
                //{
                    //var tl = pitchCard.TranslatePoint(new Point(0, 0), this);
                    //var br = pitchCard.TranslatePoint(new Point(pitchCard.Bounds.Width, pitchCard.Bounds.Height), this);
                    //System.Diagnostics.Debug.WriteLine($"[DEBUG] PitchCard real size: {br?.X - tl?.X}x{br?.Y - tl?.Y}");
                    //System.Diagnostics.Debug.WriteLine($"[DEBUG] DragSource real size: w={w}, h={h}");
                //}
            }
            else
            {
                // Find any pitch card to get the real scale
                var pitchControl = this.FindControl<Controls.PitchCanvas>("PitchArea");
                var pitchCard = pitchControl?.Children.OfType<Border>().FirstOrDefault();
                if (pitchCard != null)
                {
                    var tl = pitchCard.TranslatePoint(new Point(0, 0), this);
                    var br = pitchCard.TranslatePoint(new Point(pitchCard.Bounds.Width, pitchCard.Bounds.Height), this);
                    //System.Diagnostics.Debug.WriteLine($"[DEBUG] PitchCard real size: {br.Value.X - tl.Value.X}x{br.Value.Y - tl.Value.Y}");
                    if (tl.HasValue && br.HasValue)
                    {
                        w = br.Value.X - tl.Value.X;
                        h = br.Value.Y - tl.Value.Y;
                    }
                    else { w = 130; h = 60; }
                }
                else { w = 130; h = 60; }
            }
            // A row is much wider than a card: the card hangs in the middle under the mouse
            if (isElevenRow) _dragOffset = new Point(w / 2, h / 2);
            _activeAdorner.Width    = w;
            _activeAdorner.Height   = h;
            _dragAdornerViewbox.IsVisible = true;
            _activeAdorner.Content = vm.DraggedItem;
            _activeAdorner.IsVisible = true;
            _activeAdorner.ZIndex = 1000;
            //System.Diagnostics.Debug.WriteLine($"Ghost pos: {rootPoint.X - _dragOffset.X}, {rootPoint.Y - _dragOffset.Y}");
            //System.Diagnostics.Debug.WriteLine($"Ghost size: {w}, {h}");
            Canvas.SetLeft(_activeAdorner, rootPoint.X - _dragOffset.X);
            Canvas.SetTop(_activeAdorner,  rootPoint.Y - _dragOffset.Y);
            
            //var screenPoint = this.PointToScreen(rootPoint);
            //_dragAdornerViewbox.Margin = new Thickness(screenPoint.X - _dragOffset.X, screenPoint.Y - _dragOffset.Y, 0, 0);
            
            //Debug.WriteLine($"Canvas Parent: {_dragAdornerViewbox.Parent}");
            //Debug.WriteLine($"Canvas Parent is Canvas? {_dragAdornerViewbox.Parent is Canvas}");
            
            //Canvas.SetLeft(_activeAdorner, rootPoint.X - _dragOffset.X);
            //Canvas.SetTop(_activeAdorner,  rootPoint.Y - _dragOffset.Y);
            
            // var cardPosition = sourceControl.TranslatePoint(new Point(0, 0), this);
            // if (cardPosition.HasValue)
            // {
            //     Canvas.SetLeft(_dragAdornerViewbox, cardPosition.Value.X);
            //     Canvas.SetTop(_dragAdornerViewbox, cardPosition.Value.Y);
            // }
            // else
            // {
            //     // Fallback to mouse position
            //     Canvas.SetLeft(_dragAdornerViewbox, rootPoint.X - _dragOffset.X);
            //     Canvas.SetTop(_dragAdornerViewbox, rootPoint.Y - _dragOffset.Y);
            // }
            //var cardTopLeft = sourceControl.TranslatePoint(new Point(0, 0), this);
            // Debug.WriteLine($"=== CARD POSITION DEBUG ===");
            // Debug.WriteLine($"cardTopLeft: {cardTopLeft}");
            // Debug.WriteLine($"sourceControl.Bounds: {sourceControl.Bounds.Width} x {sourceControl.Bounds.Height}");
            // Debug.WriteLine($"rootPoint (mouse): {rootPoint.X}, {rootPoint.Y}");
            // Debug.WriteLine($"_dragOffset: {_dragOffset.X}, {_dragOffset.Y}");

        }

        Dispatcher.UIThread.Post(() =>
        {
            if (sourceControl != null)
            {
                sourceControl.RenderTransformOrigin = RelativePoint.TopLeft;
                sourceControl.RenderTransform = new ScaleTransform(1, 1);
            }
        }, DispatcherPriority.Background);

        e.Handled = true;
    }

    private bool bTest = false;
    private void OnDragMove(object? sender, PointerEventArgs e)
    {

        
        if (DataContext is not FormationViewModel vm || vm.DraggedItem == null || vm.DraggedItem.Player == null) return;

        var adorner = _activeAdorner;
        if (adorner == null) return;

        var rootPoint = e.GetPosition(this);  // Screen coordinates (0-1920)

        Canvas.SetLeft(_activeAdorner, rootPoint.X - _dragOffset.X);
        Canvas.SetTop(_activeAdorner, rootPoint.Y - _dragOffset.Y);

        var greenTopLeft = new Point(vm.PitchStartX, vm.PitchStartY);
        var greenBottomRight = new Point(vm.PitchStartX + vm.PitchWidth, vm.PitchStartY + vm.PitchHeight);

        float normX = (float)((rootPoint.X - greenTopLeft.X) / (greenBottomRight.X - greenTopLeft.X));
        float normY = (float)((rootPoint.Y - greenTopLeft.Y) / (greenBottomRight.Y - greenTopLeft.Y));

        vm.UpdateHover(new Vector2(normX, normY));
        _lastDropZone = GetDropZone(vm, rootPoint);
        
        
        var ghostWidth  = _activeAdorner?.Width  ?? 120;
        var ghostHeight = _activeAdorner?.Height ?? 63;
        var ghostRect = new Rect(rootPoint.X - _dragOffset.X, rootPoint.Y - _dragOffset.Y, 
            ghostWidth, ghostHeight);
        
        vm.CurrentDropZone = _lastDropZone;
        vm.DropTarget = FindSlotIntersecting(ghostRect);

        //Debug.WriteLine($"Green grass width: {bottomRight.Value.X - topLeft.Value.X}");
        if (_lastDropZone == DropZone.Pitch)
        {
            //var pitchCoords = vm.ConvertScreenToCoordinates(screenPos);
            var pitchCoords = new Vector2(normX, normY);
            var newZone = vm.HoverZone;
            

            if (vm.DraggedItem is PlayerCardViewModel draggedCard)
            {
                draggedCard.IsDragging = true;
                draggedCard.GhostDropZone = _lastDropZone;
                if (vm.DropTarget is PlayerCardViewModel targetCard && targetCard.Player != null)
                {
                    draggedCard.GhostZone = targetCard.Zone;
                    Position ghostPos = Floodlight.Core.Models.TacticalZoneMapper.ToPosition(draggedCard.GhostZone);
                    draggedCard.GhostStrength = (draggedCard.Player?.CalculateMatchRating(ghostPos) ?? 0) * draggedCard.FitnessFactor;
                }
                else
                {
                    if(newZone.HasValue)
                    {
                        draggedCard.GhostZone = newZone.Value;
                        Position ghostPos = Floodlight.Core.Models.TacticalZoneMapper.ToPosition(draggedCard.GhostZone);
                        if (vm.DraggedItem.Player != null)
                            draggedCard.GhostStrength = vm.DraggedItem.Player.CalculateMatchRating(ghostPos) * draggedCard.FitnessFactor;
                    }
                }
                
                
                
                
            }
        }
        else
        {
            vm.HoverZone = null;

            if (vm.DraggedItem is PlayerCardViewModel draggedCard)
            {
                draggedCard.IsDragging = true;
                //draggedCard.Location = _lastDropZone;
                draggedCard.GhostDropZone = _lastDropZone;
                

                
            }
        }

    }

    private void OnDragEnd(object? sender, PointerReleasedEventArgs e)
    {
        
        if (DataContext is not FormationViewModel vm || _dragSource == null) return;

        vm.HoverZone = null;

        _dragSource.PointerMoved -= OnDragMove;
        _dragSource.PointerReleased -= OnDragEnd;
        e.Pointer.Capture(null);

        _dragSource.Opacity = 1.0;
        _dragSource = null;

        var adorner = _activeAdorner;
        Vector2? dropPos = null;

        var rootPoint = e.GetPosition(this);  // Use 'this' (FormationView), not _dragAdornerViewbox

        // Final, authoritative zone/target at release
        _lastDropZone = GetDropZone(vm, rootPoint);
        vm.CurrentDropZone = _lastDropZone;
        vm?.DraggedItem?.IsDragging = false;
        
                
        
        if (adorner != null)
        {
            var ghostWidth  = _activeAdorner?.Width  ?? 120;
            var ghostHeight = _activeAdorner?.Height ?? 63;
    
            var ghostRect = new Rect(
                rootPoint.X - _dragOffset.X,
                rootPoint.Y - _dragOffset.Y,
                ghostWidth,
                ghostHeight);

            vm?.DropTarget = FindSlotIntersecting(ghostRect);
        }
        else
        {
            vm?.DropTarget = null;
        }
        
        //if (vm.DraggedItem?.Slot != null)
        //    vm.DraggedItem.Zone = vm.DraggedItem.Slot.Zone;

        //if (vm.DropTarget is PlayerCardViewModel targetCard && targetCard.Slot != null)
        //    targetCard.Zone = targetCard.Slot.Zone;

        if (_lastDropZone == DropZone.Pitch)
        {
            var pitchControl = GetAreaControl<Controls.PitchCanvas>(DropZone.Pitch);
            if (pitchControl != null)
            {
                double width  = _activeAdorner?.Width  ?? 130;
                double height = _activeAdorner?.Height ?? 60;

                var centerPoint = new Vector2(
                    (float)(rootPoint.X - _dragOffset.X + width / 2), 
                    (float)(rootPoint.Y - _dragOffset.Y + height / 2)
                );

                dropPos = vm?.ConvertScreenToCoordinates(centerPoint);
            }
        }

        //Show the original Zone
        vm?.DraggedItem?.GhostDropZone = DropZone.Pitch;

        vm?.DropCommand.Execute(dropPos);
        if (_lastDropZone == DropZone.Pitch)
            vm?.AnalyzeFormation();

        if (adorner != null)
        {
            adorner.IsVisible = false;
            adorner.Content = null;
        }
        if (_dragAdornerViewbox != null)
            _dragAdornerViewbox.IsVisible = false;

        vm?.DraggedItem?.GhostDropZone = DropZone.Invalid;
        vm?.DraggedItem = null;
        vm?.DropTarget = null;
        e.Handled = true;
    }

    private PlayerCardViewModel? FindSlotIntersecting(Rect ghostRect)
    {
        if (DataContext is not FormationViewModel vm) return null;
        if (_elevenTarget != null) return _elevenTarget;

            PlayerCardViewModel? CheckItems(Control? container)
            {
                if (container == null) return null;

                var items = container is Controls.PitchCanvas pitch
                    ? pitch.Children.OfType<Border>()
                    : container.GetVisualDescendants().OfType<Border>();

                // Cards can overlap: the one covered most is meant
                PlayerCardViewModel? best = null;
                double bestArea = 0;

                foreach (var item in items)
                {
                    if (item.DataContext is PlayerCardViewModel card && card != vm.DraggedItem)
                    {
                        var itemPos = item.TranslatePoint(new Point(), this);
                        if (itemPos.HasValue)
                        {
                            var itemBottomRight = item.TranslatePoint(
                                new Point(item.Bounds.Width, item.Bounds.Height), this);
    
                            var itemRect = itemBottomRight.HasValue
                                ? new Rect(itemPos.Value.X, itemPos.Value.Y,
                                    itemBottomRight.Value.X - itemPos.Value.X,
                                    itemBottomRight.Value.Y - itemPos.Value.Y)
                                : new Rect(itemPos.Value, item.Bounds.Size);

                            var overlap = itemRect.Intersect(ghostRect);
                            double area = overlap.Width * overlap.Height;
                            if (area > bestArea)
                            {
                                bestArea = area;
                                best = card;
                            }
                        }
                    }
                }

                return best;
            }

            if (_lastDropZone == DropZone.Pitch)
                return CheckItems(GetAreaControl<Controls.PitchCanvas>(DropZone.Pitch));
            if (_lastDropZone == DropZone.BenchArea)
                return CheckItems(GetAreaControl<Border>(DropZone.BenchArea));
            if (_lastDropZone == DropZone.PlayerList)
                return _standsTarget;

            return null;
        }
}