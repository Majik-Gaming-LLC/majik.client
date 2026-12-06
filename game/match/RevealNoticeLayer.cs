using Godot;
using Majik.Client.Game.Table.Prompts;
using Majik.Client.Game.Theme;
using Majik.Client.Game.Ui;
using Majik.Client.Ui.Board;
using Majik.Client.Presentation.Cards;
using Majik.Client.Presentation.Match;
using Majik.Client.Ui.Interaction;
using MatchScreen = Majik.Client.Game.Scenes.Match;
using V = Majik.Client.Game.Theme.NightglassTheme.V;

namespace Majik.Client.Game.Table;

/// <summary>
/// #164: shows the reveal or look notice at the front of <see cref="MatchViewModel.Reveals"/> in a modal on
/// the match screen's modal layer, over any question the engine is asking, until the viewer presses OK,
/// Enter, Space or Esc. No timer closes it. It answers nothing to the engine (no prompt waits on it), so
/// the game and the other player go on.
/// </summary>
public sealed class RevealNoticeLayer(MatchScreen screen)
{
    /// <summary>The answer tag of the OK button (debug driver).</summary>
    public const string OkTag = "reveal-ok";

    private ModalShell? _shell;
    private int _version = -1;

    /// <summary>The notice modal on screen now, or null.</summary>
    public ModalShell? Open => _shell != null && GodotObject.IsInstanceValid(_shell) && !_shell.HasMeta(ModalShell.ClosingMeta) ? _shell : null;

    /// <summary>Bring the screen in line with the queue; cheap, called every frame.</summary>
    public void Sync()
    {
        var vm = screen.Vm;
        var notice = vm.Reveals.Current;
        if (notice == null)
        {
            Open?.Close();
            _shell = null;
            return;
        }
        var shell = Open;
        if (shell == null || _version != vm.Reveals.Version)
        {
            shell?.Close();
            shell = _shell = new ModalShell();
            screen.ModalLayer.AddChild(shell);
            _version = vm.Reveals.Version;
            Build(shell, notice, vm);
            shell.FocusFirstButton();
        }
        // A question the engine asked meanwhile opens its own modal: this one stays in front of it.
        if (screen.ModalLayer.GetChildCount() > 0 && screen.ModalLayer.GetChild(-1) != shell) screen.ModalLayer.MoveChild(shell, -1);
        if (shell.GetViewport()?.GuiGetFocusOwner() is not { } owner || !shell.IsAncestorOf(owner)) shell.EnsureFocus();
    }

    private static void Build(ModalShell shell, RevealNotice notice, MatchViewModel vm)
    {
        shell.Set(RevealCopy.Eyebrow(notice), RevealCopy.Title(notice, vm.ViewerId, id => id == vm.View.You.Id ? "You" : id == vm.View.Opponent.Id ? vm.View.Opponent.ShortName : null),
            RevealCopy.Sub(notice));
        shell.Body.AddChild(ModalController.CardRow(notice.Cards.Select(c =>
            (Control)new CardTile(CardFace.FromName(c.Name, vm.Cards), Tokens.CardModal))));
        ModalController.Tagged(shell.AddButton(RevealCopy.Ok, V.Primary, () => Acknowledge(vm)), OkTag);
    }

    private static void Acknowledge(MatchViewModel vm) => vm.AcknowledgeReveal();

    /// <summary>Enter, Space or Esc with a notice shown: acknowledge it. False when none is shown.</summary>
    public bool Acknowledge()
    {
        if (Open == null) return false;
        Acknowledge(screen.Vm);
        return true;
    }
}
