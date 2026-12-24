using System;
using System.Linq;
using HutongGames.PlayMaker;

namespace DeckCore;

/// <summary>
/// Opens the game's own inventory the way its button does: the inventory's state machine waits in a state that listens for
/// the button, and this sends the event that listener would send. All of the game's checks after that still apply.
/// </summary>
internal static class Menu
{
    public static bool Press(PlayMakerFSM fsm, Action<FsmStateAction> before = null)
    {
        var state = fsm.Fsm.ActiveState;
        foreach (var action in state?.Actions ?? new FsmStateAction[0])
        {
            var kind = action.GetType().Name;
            if (kind != "ListenForInventory" && kind != "ListenForInventoryShortcut") continue;
            if (!(Peek.Get(action, kind == "ListenForInventory" ? "wasPressed" : "WasPressed") is FsmEvent pressed)) continue;
            before?.Invoke(action);
            fsm.Fsm.Event(pressed);
            return true;
        }
        Deck.Warn("menu " + state?.Name, "The inventory is in '" + state?.Name + "', which does not listen for its button (" +
            string.Join(", ", (state?.Actions ?? new FsmStateAction[0]).Select(a => a.GetType().Name).ToArray()) + ").");
        return false;
    }
}
