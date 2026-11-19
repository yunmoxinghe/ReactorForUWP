using System.Runtime.CompilerServices;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using WinUI = Windows.UI.Xaml.Controls;
using MuxControls = Microsoft.UI.Xaml.Controls;

namespace Microsoft.UI.Reactor.Core;

/// <summary>
/// Per-CLR-type pool (cap 32) that recycles unmounted WinUI FrameworkElement instances.
/// V1: pools only non-interactive controls (no event handlers to worry about).
/// </summary>
public sealed class ElementPool : IDisposable
{
    /// <summary>
    /// Tracks UIElements that have had GetElementVisual() called on them.
    /// These elements permanently lose the ability to use XAML implicit transition APIs
    /// (OpacityTransition, ScaleTransition, etc.), so they must not be pooled — a future
    /// user of the element might need those APIs.
    /// </summary>
    private static readonly ConditionalWeakTable<UIElement, object> _compositorTainted = new();

    /// <summary>
    /// Marks a UIElement as having been accessed via GetElementVisual().
    /// Called by reconciler code that touches the composition Visual.
    /// </summary>
    internal static void MarkCompositorTainted(UIElement element)
    {
        _compositorTainted.AddOrUpdate(element, true);
    }

    internal static bool IsCompositorTainted(UIElement element)
    {
        return _compositorTainted.TryGetValue(element, out _);
    }

    private const int MaxPerType = 32;

    /// <summary>
    /// When false, TryRent always returns null and Return is a no-op.
    /// Useful for scenarios like the live previewer where recycled controls
    /// with stale property state can cause visual glitches.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// The exact runtime types <see cref="TryRent"/> and <see cref="Return"/> recycle.
    /// Membership is tested with <see cref="HashSet{T}.Contains"/> on
    /// <see cref="object.GetType"/>, so it is an <em>exact</em>-type set: a subclass of a
    /// listed type is not poolable. <c>CheckBox</c> and <c>RelativePanel</c> are the cases
    /// that catch people out — they pass the <c>Control</c> and <c>Panel</c> gates
    /// <c>ApplyModifiers</c> dispatches on, but they are not here.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This list is mirrored by name in <c>ModifierTable.PoolableTypeNames</c>
    /// (namespace <c>Microsoft.UI.Reactor.Analyzers</c>, assembly <c>Reactor.Analyzers</c>),
    /// whose <c>ModifierTable.IsPoolableTypeName</c> membership test <c>PoolResetSetAnalyzer</c>
    /// uses to decide whether <c>REACTOR_POOL_001</c> (the receiver is recycled, so the write
    /// is unwound on pool return) or <c>REACTOR_MOD_002</c>
    /// (the receiver is not recycled, so the write is never unwound — it costs the element's
    /// structural skip, not the value) describes a <c>.Set</c> write. The analyzer targets
    /// <c>netstandard2.0</c> and cannot reference this assembly, hence the copy.
    /// </para>
    /// <para>
    /// Adding or removing a type here without updating that mirror fails
    /// <c>Analyzer_Poolable_Type_Mirror_Matches_ElementPool</c>, and adding one that
    /// <see cref="CleanElement"/> does not reset fails
    /// <c>Every_Poolable_Gated_Receiver_Is_Released_By_CleanElement</c>.
    /// </para>
    /// </remarks>
    private static readonly HashSet<Type> PoolableTypes = new()
    {
        typeof(TextBlock),
        typeof(WinUI.RichTextBlock),
        typeof(WinUI.StackPanel),
        typeof(WinUI.Grid),
        typeof(WinUI.Border),
        typeof(WinUI.ScrollViewer),
        typeof(WinUI.Canvas),
        typeof(WinUI.Viewbox),
        typeof(MuxControls.ProgressBar),
        typeof(MuxControls.ProgressRing),
        typeof(WinUI.Image),
        typeof(MuxControls.InfoBadge),
        // Interactive controls — safe to pool because the Tag-based event pattern
        // reads the current element from Tag at invocation time, so recycled controls
        // automatically dispatch to the new element's callbacks after SetElementTag.
        typeof(WinUI.Button),
        typeof(TextBox),
        typeof(WinUI.ToggleSwitch),
    };

    private readonly Dictionary<Type, Stack<FrameworkElement>> _pools = new();

    /// <summary>
    /// Force WinUI to fully release an element's internal parent state. Returns false if the
    /// element is broken (can't be re-parented) and should not be pooled.
    /// </summary>
    /// <remarks>
    /// <para>
    /// P3(UWP) —— 原实现把元素塞进一个 scratch <c>StackPanel</c> 再摘出来，吃的是 WinUI 3
    /// 「Add 会先把元素从旧父级摘掉」这个隐式行为。UWP 的 <c>UIElementCollection.Add</c>
    /// **不这么做**，直接抛 COMException「Element is already the child of another element」。
    /// 实测（UwpLifecycleProbe，2026-11-03）栈：
    /// </para>
    /// <code>
    /// UIElementCollection.Add ← ElementPool.ForceDetach ← ElementPool.Return
    ///   ← Reconciler.UnmountAndPool ← Reconciler.RemoveChildWithExitTransition
    /// </code>
    /// <para>
    /// 后果比"一条噪音日志"严重：那个 catch 把元素判成"状态损坏、不可入池"，于是 UWP 下
    /// 池化等于全废（每次卸载都丢一个元素、下次渲染重建）。这里改成显式摘除——沿父级
    /// 把元素从真正的容器里移除，语义与 WinUI 3 的隐式摘除一致，也不再需要一个额外面板。
    /// </para>
    /// </remarks>
    private bool ForceDetach(FrameworkElement element)
    {
        try
        {
            DetachFromCurrentParent(element);
            return true;
        }
        catch (global::System.Runtime.InteropServices.COMException)
        {
            // Element has broken WinUI internal state — not safe to pool.
            return false;
        }
        catch (Exception e) when (e is not OutOfMemoryException and not StackOverflowException)
        {
            // No WinUI thread (e.g. unit tests) — skip validation, allow pooling.
            return true;
        }
    }

    /// <summary>
    /// 沿父级链把 <paramref name="element"/> 从它当前的容器里摘掉。已经是无父状态时是空操作。
    /// </summary>
    private static void DetachFromCurrentParent(FrameworkElement element)
    {
        switch (element.Parent)
        {
            case WinUI.Panel panel:
                panel.Children.Remove(element);
                break;
            case WinUI.Border border when ReferenceEquals(border.Child, element):
                border.Child = null;
                break;
            case WinUI.ContentControl content when ReferenceEquals(content.Content, element):
                content.Content = null;
                break;
            // ContentPresenter 在 UWP 下不是 ContentControl（直接派生 FrameworkElement），单独一支。
            case WinUI.ContentPresenter presenter when ReferenceEquals(presenter.Content, element):
                presenter.Content = null;
                break;
            case WinUI.UserControl uc when ReferenceEquals(uc.Content, element):
                uc.Content = null;
                break;
            // WinUI 2.8 的 ScrollView 派生自 Windows.UI.Xaml.Controls.Control，
            // 不是 ContentControl（官方 idl：ScrollView.idl:18
            // `unsealed runtimeclass ScrollView : Windows.UI.Xaml.Controls.Control`），
            // 它自己声明 `[contentproperty("Content")] UIElement Content`。
            // 因此 ContentControl 分支接不住它：挂在 ScrollView.Content 下的可池化
            // 元素卸载时会带着旧父级入池，下次 TryRent 再挂到新父级就触发
            // "Element is already the child of another element" 的 XAML stowed exception。
            case MuxControls.ScrollView sv when ReferenceEquals(sv.Content, element):
                sv.Content = null;
                break;
            case Windows.UI.Xaml.Controls.Primitives.Popup popup when ReferenceEquals(popup.Child, element):
                popup.Child = null;
                break;
        }
    }

    /// <summary>
    /// Try to rent an element of the given type from the pool.
    /// Returns null if the pool is empty or the type is not poolable.
    /// </summary>
    // <snippet:pool-rent>
    public FrameworkElement? TryRent(Type type)
    {
        if (!Enabled) return null;
        var key = type;
        if (!PoolableTypes.Contains(key)) return null;
        if (!_pools.TryGetValue(key, out var stack) || stack.Count == 0) return null;
        var item = stack.Pop();
        return item;
    }
    // </snippet:pool-rent>

    /// <summary>
    /// Return an element to the pool after unmount. Cleans it first.
    /// Silently drops if the type is not poolable or the pool is full.
    /// </summary>
    // <snippet:pool-return>
    public void Return(FrameworkElement element)
    {
        if (!Enabled) return;
        var type = element.GetType();
        if (!PoolableTypes.Contains(type)) return;

        // Don't pool elements that had GetElementVisual() called — they permanently
        // lose XAML implicit transition API access (OpacityTransition, etc.).
        if (IsCompositorTainted(element)) return;

        if (!_pools.TryGetValue(type, out var stack))
        {
            stack = new Stack<FrameworkElement>();
            _pools[type] = stack;
        }

        if (stack.Count >= MaxPerType) return;
        // </snippet:pool-return>

        // Detach from parent before pooling — WinUI doesn't allow an element in two parents.
        // Use FrameworkElement.Parent (works even for detached trees, unlike VisualTreeHelper).
        DetachFromParent(element);

        // 第二遍显式摘除（P3(UWP)：原来那个 scratch panel 的 round-trip 在 UWP 下
        // 本身就会抛 "Element is already the child of another element"）。
        // 失败说明元素状态已损坏，不能入池。
        if (!ForceDetach(element))
        {
            return;
        }

        // 池化的硬不变量：入池元素必须已无父级。
        // 上面两个 switch 只枚举了已知的父容器形状；WinUI 2 的模板化内容宿主
        // （ScrollView/InfoBar/TabViewItem/…）随时可能让 Parent 落到未列出的类型上。
        // 那种情况下宁可丢弃、重建，也不能把带旧父级的元素塞进池里 —— 下一次
        // TryRent 把它挂到新父级时，UWP XAML 会抛 "Element is already the child of
        // another element"，以 0xc000027b stowed exception 直接终结进程，且栈上只剩
        // Application.Start，极难定位。这是对所有未识别父容器形状的兜底。
        if (element.Parent is not null)
        {
            return;
        }

        CleanElement(element);
        stack.Push(element);
    }

    /// <summary>
    /// Remove an element from its current parent so it can be safely re-parented.
    /// Uses FrameworkElement.Parent which works even for detached trees
    /// (unlike VisualTreeHelper.GetParent which requires a live visual tree).
    /// </summary>
    private static void DetachFromParent(FrameworkElement element)
    {
        var parent = element.Parent;
        switch (parent)
        {
            case WinUI.Panel panel:
                panel.Children.Remove(element);
                break;
            case WinUI.Border border when ReferenceEquals(border.Child, element):
                border.Child = null;
                break;
            case WinUI.ScrollViewer sv when ReferenceEquals(sv.Content, element):
                sv.Content = null;
                break;
            case WinUI.ContentControl cc when ReferenceEquals(cc.Content, element):
                cc.Content = null;
                break;
            case WinUI.UserControl uc when ReferenceEquals(uc.Content, element):
                uc.Content = null;
                break;
            // UWP 下 ContentPresenter 不派生自 ContentControl（直接派生 FrameworkElement），
            // 模板化内容宿主（含 WinUI2 ScrollView 的模板部件）会以它为 Parent。
            case WinUI.ContentPresenter presenter when ReferenceEquals(presenter.Content, element):
                presenter.Content = null;
                break;
            // WinUI 2.8 ScrollView : Control（非 ContentControl），Content 由自己声明。
            // 见 DetachFromCurrentParent 中的同源说明。
            case MuxControls.ScrollView sv when ReferenceEquals(sv.Content, element):
                sv.Content = null;
                break;
        }
    }

    /// <summary>
    /// Empties all per-type stacks.
    /// Called from <see cref="Reconciler.Dispose"/> to release pooled elements.
    /// </summary>
    public void Clear()
    {
        foreach (var stack in _pools.Values)
            stack.Clear();
        _pools.Clear();
    }

    /// <summary>
    /// Reset an element to a clean state suitable for reuse.
    /// </summary>
    internal static void CleanElement(FrameworkElement fe)
    {
        // Common properties
        Reconciler.ClearElementTag(fe);
        // Refresh snapshots hold the previous renter's element graphs and describe its mount.
        Reconciler.ClearRefreshSnapshots(fe);
        // SECURITY (TASK-060): clear the Current* user-handler delegates on
        // pool return so a pooled control can't fire the previous component's
        // captured rerender closure into the next mount. The underlying
        // trampoline subscription stays attached — that's intentional, see
        // the comment block in Reconciler.cs above ModifierEventHandlerState.
        Reconciler.ClearCurrentEventHandlers(fe);
        fe.Tag = null;
        // Resources keys the previous renter's .Resources(...) overrides wrote. Mount applies
        // overrides only for an element that declares some, so without this a renter that
        // declares none would inherit them. Keys set outside Reactor are left alone.
        Reconciler.RemoveManagedResourceKeys(fe);
        // Reset via ClearValue, not by assigning the DP default: a local value outranks
        // every Style setter, so writing e.g. HorizontalAlignment.Stretch would hand the
        // next renter a control that can never show its default style's alignment
        // (issue #952). ClearValue is what makes a recycled control indistinguishable
        // from a freshly-constructed one, which is the pool's whole contract.
        fe.ClearValue(FrameworkElement.MarginProperty);
        fe.ClearValue(FrameworkElement.WidthProperty);
        fe.ClearValue(FrameworkElement.HeightProperty);
        fe.ClearValue(FrameworkElement.MinWidthProperty);
        fe.ClearValue(FrameworkElement.MinHeightProperty);
        fe.ClearValue(FrameworkElement.MaxWidthProperty);
        fe.ClearValue(FrameworkElement.MaxHeightProperty);
        fe.ClearValue(FrameworkElement.HorizontalAlignmentProperty);
        fe.ClearValue(FrameworkElement.VerticalAlignmentProperty);
        fe.ClearValue(UIElement.OpacityProperty);
        fe.ClearValue(UIElement.VisibilityProperty);
        fe.ClearValue(FrameworkElement.RenderTransformProperty);
        fe.ClearValue(FrameworkElement.FlowDirectionProperty);
        // A context flyout is a live object graph owned by the previous renter's component.
        // Without this, right-clicking a recycled control shows the *previous* element's menu.
        fe.ClearValue(UIElement.ContextFlyoutProperty);

        // Issue #522 defense-in-depth — the in-place Update path clears the
        // synthesized themed Style when an element transitions ThemeBindings
        // set → unset, but a full unmount (the element is removed entirely,
        // not transitioned) does not. Without clearing here, a control that
        // was themed would carry that Style into the pool and the next
        // unrelated element to rent it would inherit the prior brushes.
        // Gated on Style being non-null so non-themed controls (the common
        // case) skip the redundant COM call.
        if (fe.Style is not null)
            fe.ClearValue(FrameworkElement.StyleProperty);

        // Clear accessibility / automation properties so pooled controls don't
        // carry stale UIA state (Name, LabeledBy, LiveSetting, etc.) into reuse.
        fe.ClearValue(Windows.UI.Xaml.Automation.AutomationProperties.NameProperty);
        fe.ClearValue(Windows.UI.Xaml.Automation.AutomationProperties.AutomationIdProperty);
        fe.ClearValue(Windows.UI.Xaml.Automation.AutomationProperties.HelpTextProperty);
        fe.ClearValue(Windows.UI.Xaml.Automation.AutomationProperties.FullDescriptionProperty);
        fe.ClearValue(Windows.UI.Xaml.Automation.AutomationProperties.LandmarkTypeProperty);
        fe.ClearValue(Windows.UI.Xaml.Automation.AutomationProperties.AccessibilityViewProperty);
        // Issue #162: chart label/tick subtree-hiding (and any other code path) sets
        // IsHitTestVisible / IsTabStop imperatively on poolable controls. The pool already
        // resets AccessibilityView above; it must also reset these two so a control hidden
        // inside a custom label can't return to the pool non-tabbable / non-hit-testable and
        // silently poison the next unrelated renter that doesn't re-set them.
        //
        // Both are cleared on `fe`, not under an `is Control` narrowing. WinUI 3 declares
        // IsTabStop on UIElement and ApplyModifiers writes it ungated (`fe.IsTabStop = …`),
        // so `.IsTabStop(false)` reaches every element — including the poolable non-Controls
        // TextBlock, RichTextBlock, Grid, StackPanel, Border, Canvas, Viewbox and Image.
        // Clearing it only for Control left every one of those able to carry a stale tab stop
        // into its next renter, which is the #985 shape; the narrower Control.IsTabStopProperty
        // also names the same underlying DP, so this is a widening, not a retarget.
        fe.ClearValue(UIElement.IsHitTestVisibleProperty);
        fe.ClearValue(WinUI.Control.IsTabStopProperty);

        // Issue #985: six common modifiers are written by ApplyModifiers onto receivers
        // this method never reset, so a pooled control handed its previous renter's local
        // Padding / CornerRadius / BorderThickness / BorderBrush / Background / IsEnabled
        // to the next one — and a local value outranks every Style setter (same precedence
        // trap as #952, but caused by a *missing* reset rather than a wrong-shaped one).
        //
        // These live here, in the FE-common region, rather than in the type-specific arms
        // below because that is where they belong: the chain mirrors ApplyModifiers' own
        // receiver dispatch, so one clear covers every receiver the modifier can be written
        // to. It is no longer a workaround. Until issue #1193 the consistency invariants
        // stopped scanning at the type dispatch, so a clear placed after it was invisible to
        // them and ModifierTable could keep claiming the property was not pool-reset — which
        // is why #985 and #950 moved clears up here in the first place. CleanElementScan now
        // reads the whole method and attributes each reset to its receiver, so placement is
        // free again and a type-specific property can be cleared in its own arm.
        //
        // The chain mirrors ApplyModifiers' receiver types for the receivers that are actually
        // pooled (Reconciler.cs): Padding → Control | Border | Grid | StackPanel | TextBlock,
        // CornerRadius / BorderBrush / BorderThickness → Control | Border | Grid | StackPanel,
        // Background → Panel | Control | Border, IsEnabled → Control.
        // Both content-alignment properties also belong to Control (#1013).
        // These border-box modifier gates also admit RelativePanel, which gets no clear
        // here because RelativePanel is not in PoolableTypes — it is never returned to the
        // pool, so there is no local value for a later renter to inherit. Canvas is the
        // opposite case and is covered: it is poolable, and the only gate that admits it is
        // Background, which the Panel arm clears for every Panel.
        //
        // Two claims live here and only the first is structural. Dispatch: Control, Border,
        // Panel and TextBlock are pairwise disjoint, so `else if` selects exactly one arm —
        // true regardless of what the gates say. Coverage is not: each arm clears a
        // per-property allow-list, and the Panel arm clears Background for every Panel but
        // Padding and CornerRadius only for Grid and StackPanel, because Panel itself
        // declares neither. Any other poolable Panel subclass added to one of those gates
        // lands in this arm and gets no clear — the disjointness sentence stays true while
        // the guarantee it implies quietly narrows. Widening a gate obliges you to widen the
        // arm, and that is not hypothetical: #1003 widened Padding/CornerRadius to the
        // concrete panels and this arm had to grow with it in the same merge.
        // Two tests in ModifierUnsetClearValueTests now make that reminder mechanical rather
        // than a matter of vigilance, and each was measured firing alone: widening a
        // poolResetGate the pool does not honour trips
        // Every_Pool_Reset_Gate_Matches_The_Poolable_Intersection, and widening controlGate
        // and poolResetGate together without growing this arm trips
        // Every_Poolable_Gated_Receiver_Is_Released_By_CleanElement. Both range over
        // gate ∩ PoolableTypes — the reachable subset of #1017, which remains open for the
        // non-poolable receivers a gate may also admit.
        if (fe is Control resetControl)
        {
            resetControl.ClearValue(Control.PaddingProperty);
            resetControl.ClearValue(Control.CornerRadiusProperty);
            resetControl.ClearValue(Control.BorderThicknessProperty);
            resetControl.ClearValue(Control.BorderBrushProperty);
            resetControl.ClearValue(Control.BackgroundProperty);
            resetControl.ClearValue(Control.IsEnabledProperty);
            resetControl.ClearValue(Control.HorizontalContentAlignmentProperty);
            resetControl.ClearValue(Control.VerticalContentAlignmentProperty);
        }
        else if (fe is WinUI.Border resetBorder)
        {
            resetBorder.ClearValue(WinUI.Border.PaddingProperty);
            resetBorder.ClearValue(WinUI.Border.CornerRadiusProperty);
            resetBorder.ClearValue(WinUI.Border.BorderThicknessProperty);
            resetBorder.ClearValue(WinUI.Border.BorderBrushProperty);
            resetBorder.ClearValue(WinUI.Border.BackgroundProperty);
        }
        else if (fe is WinUI.Panel resetPanel)
        {
            // Panel itself declares only Background; Padding and CornerRadius are declared by
            // the concrete panel types, so they nest under this arm instead of forming a
            // second receiver chain lower down. Both forms run and both sit above the type
            // dispatch, but one chain keeps the receiver gating in a single place and avoids
            // declaring resetStack twice in two scopes that must be kept in agreement.
            resetPanel.ClearValue(WinUI.Panel.BackgroundProperty);
            if (resetPanel is WinUI.Grid resetGrid)
            {
                resetGrid.ClearValue(WinUI.Grid.PaddingProperty);
                resetGrid.ClearValue(WinUI.Grid.CornerRadiusProperty);
                resetGrid.ClearValue(WinUI.Grid.BorderThicknessProperty);
                resetGrid.ClearValue(WinUI.Grid.BorderBrushProperty);
            }
            else if (resetPanel is WinUI.StackPanel resetStack)
            {
                resetStack.ClearValue(WinUI.StackPanel.PaddingProperty);
                resetStack.ClearValue(WinUI.StackPanel.CornerRadiusProperty);
                resetStack.ClearValue(WinUI.StackPanel.BorderThicknessProperty);
                resetStack.ClearValue(WinUI.StackPanel.BorderBrushProperty);
            }
        }
        else if (fe is TextBlock resetText)
        {
            // TextBlock's padding reset predates #985 (it arrived with #950) but lived in
            // the case arm below, where no scanner could reach it — so ModifierTable's claim
            // that Padding is pool-reset on TextBlock was the one receiver in the gate that
            // nothing verified. Deleting the line used to break no test. Now it does, and
            // since #1193 it would be verified in the case arm too.
            resetText.ClearValue(TextBlock.PaddingProperty);
        }

        // spec 059: clear the TitleBar.IsDragRegion attached prop so a pooled
        // control marked .IsDragRegion(...) can't poison the next renter.
        fe.ClearValue(WinUI.TitleBar.IsDragRegionProperty);
        fe.ClearValue(Windows.UI.Xaml.Automation.AutomationProperties.IsRequiredForFormProperty);
        fe.ClearValue(Windows.UI.Xaml.Automation.AutomationProperties.LiveSettingProperty);
        fe.ClearValue(Windows.UI.Xaml.Automation.AutomationProperties.PositionInSetProperty);
        fe.ClearValue(Windows.UI.Xaml.Automation.AutomationProperties.SizeOfSetProperty);
        fe.ClearValue(Windows.UI.Xaml.Automation.AutomationProperties.LevelProperty);
        fe.ClearValue(Windows.UI.Xaml.Automation.AutomationProperties.ItemStatusProperty);
        fe.ClearValue(Windows.UI.Xaml.Automation.AutomationProperties.LabeledByProperty);
        // Spec 057 CR-002: also clear the relationship-list automation properties so a
        // pooled control doesn't carry stale DescribedBy/FlowsTo/FlowsFrom targets, and
        // drop any XYFocus navigation references for the same reason.
        fe.ClearValue(Windows.UI.Xaml.Automation.AutomationProperties.DescribedByProperty);
        fe.ClearValue(Windows.UI.Xaml.Automation.AutomationProperties.FlowsToProperty);
        fe.ClearValue(Windows.UI.Xaml.Automation.AutomationProperties.FlowsFromProperty);
        fe.ClearValue(WinUI.Control.XYFocusUpProperty);
        fe.ClearValue(WinUI.Control.XYFocusDownProperty);
        fe.ClearValue(WinUI.Control.XYFocusLeftProperty);
        fe.ClearValue(WinUI.Control.XYFocusRightProperty);
        // Same reasoning for the ToolTipService attached properties: the in-place
        // Update path clears them on a set → unset transition, but a full unmount
        // does not, so a pooled control would carry a stale tooltip (and its
        // placement / placement target) into the next unrelated renter.
        fe.ClearValue(WinUI.ToolTipService.ToolTipProperty);
        fe.ClearValue(WinUI.ToolTipService.PlacementProperty);
        fe.ClearValue(WinUI.ToolTipService.PlacementTargetProperty);
        fe.ClearValue(Windows.UI.Xaml.Automation.AutomationProperties.HeadingLevelProperty);
        fe.ClearValue(UIElement.AccessKeyProperty);

        // Clear flex attached properties so pooled controls don't carry stale
        // Grow/Shrink/Basis values into their next parent FlexPanel.
        fe.ClearValue(Layout.FlexPanel.GrowProperty);
        fe.ClearValue(Layout.FlexPanel.ShrinkProperty);
        fe.ClearValue(Layout.FlexPanel.BasisProperty);
        fe.ClearValue(Layout.FlexPanel.FlexMinWidthProperty);
        fe.ClearValue(Layout.FlexPanel.FlexMinHeightProperty);
        fe.ClearValue(Layout.FlexPanel.AlignSelfProperty);
        fe.ClearValue(Layout.FlexPanel.PositionProperty);
        fe.ClearValue(Layout.FlexPanel.LeftProperty);
        fe.ClearValue(Layout.FlexPanel.TopProperty);
        fe.ClearValue(Layout.FlexPanel.RightProperty);
        fe.ClearValue(Layout.FlexPanel.BottomProperty);

        // Type-specific cleanup
        switch (fe)
        {
            case WinUI.Panel panel:
                panel.Children.Clear();
                break;
            case WinUI.Border border:
                border.Child = null;
                // Border's five modifier-backed DPs are cleared in the FE-common block
                // above (issue #985) so the consistency scan can see them.
                break;
            case WinUI.ScrollViewer sv:
                sv.Content = null;
                Reconciler.ClearRichTextScrollAnchor(sv);
                break;
            case WinUI.Viewbox vb:
                vb.Child = null;
                vb.ClearValue(WinUI.Viewbox.StretchProperty);
                vb.ClearValue(WinUI.Viewbox.StretchDirectionProperty);
                break;
            case TextBlock tb:
                tb.Text = "";
                // Deliberately NOT ClearValue, unlike the arms above: TextBlock.FontSize
                // participates in property inheritance, so clearing it lets a recycled
                // TextBlock pick up an ancestor's font size instead of the WinUI default
                // and silently re-flow text. Whether the pool should adopt inheritance
                // here is a real question, but it is a rendering change independent of
                // issue #952 (FontSize's ApplyModifiers unset arm already clears), so it
                // is left for its own change.
                //
                // These nine were invisible to the pool/analyzer consistency invariants until
                // issue #1193 widened CleanElementScan past this dispatch — they are declared on
                // TextBlock alone, so unlike Padding below they could not be relocated into the
                // FE-common chain to be seen. Each now has a ModifierTable row, and the scan
                // attributes them to TextBlock rather than to FrameworkElement, which is what
                // keeps the same write on a RichTextBlock from inheriting a claim about an arm
                // that only clears Blocks.
                tb.FontSize = 14; // WinUI default
                tb.ClearValue(TextBlock.FontWeightProperty);
                tb.ClearValue(TextBlock.FontStyleProperty);
                tb.ClearValue(TextBlock.TextWrappingProperty);
                tb.ClearValue(TextBlock.TextAlignmentProperty);
                tb.ClearValue(TextBlock.TextTrimmingProperty);
                tb.ClearValue(TextBlock.IsTextSelectionEnabledProperty);
                tb.ClearValue(TextBlock.FontFamilyProperty);
                // Padding moved to the FE-common chain above (issue #985) so the pool ⇄
                // analyzer consistency scan can see it — ModifierTable's Padding row names
                // TextBlock in its control gate, and a clear the scan cannot reach is a
                // claim nothing verifies.
                break;
            case WinUI.RichTextBlock rtb:
                Reconciler.CancelInlineUiExtentPin(rtb);
                rtb.Blocks.Clear();
                break;
            case MuxControls.ProgressBar pb:
                pb.IsIndeterminate = false;
                pb.Value = 0;
                pb.Minimum = 0;
                pb.Maximum = 100;
                pb.ShowError = false;
                pb.ShowPaused = false;
                break;
            case MuxControls.ProgressRing pr:
                pr.IsIndeterminate = false;
                pr.IsActive = true;
                pr.Value = 0;
                pr.Minimum = 0;
                pr.Maximum = 100;
                break;
            case WinUI.Image img:
                img.Source = null;
                break;
            case MuxControls.InfoBadge badge:
                badge.Value = -1; // WinUI default (hidden)
                break;

            // Interactive controls — reset transient state so no state leaks between uses.
            // Event handlers are NOT removed: the Tag-based pattern reads the current
            // element from Tag at invocation time, so stale closures are harmless.
            case WinUI.Button button:
                button.Content = null;
                button.Flyout = null;
                VisualStateManager.GoToState(button, "Normal", false);
                break;
            case TextBox textBox:
                textBox.ClearValue(TextBox.TextProperty);
                textBox.PlaceholderText = "";
                textBox.Header = null;
                textBox.IsReadOnly = false;
                textBox.AcceptsReturn = false;
                textBox.ClearValue(TextBox.TextWrappingProperty);
                VisualStateManager.GoToState(textBox, "Normal", false);
                break;
            case WinUI.ToggleSwitch toggle:
                toggle.ClearValue(WinUI.ToggleSwitch.IsOnProperty);
                toggle.OnContent = null;
                toggle.OffContent = null;
                toggle.Header = null;
                VisualStateManager.GoToState(toggle, "Normal", false);
                break;
        }
    }

    public void Dispose()
    {
        foreach (var stack in _pools.Values)
        {
            while (stack.Count > 0)
            {
                var element = stack.Pop();
                if (element is IDisposable disposable)
                {
                    disposable.Dispose();
                }
            }
        }
        _pools.Clear();
    }
}
