using BepInEx;
using DeckCore;

namespace SilkDeck;

/// <summary>Shows Silksong on DroidDeck's bottom screen. It changes no tool, stat or save; "open" presses the inventory button.</summary>
[BepInPlugin("cdsretrocorner.silksong.silkdeck", "SilkDeck", "0.1.0")]
public class Plugin : BaseUnityPlugin
{
    void Awake() => Deck.Start(Logger, 27441, new Silk());
}
