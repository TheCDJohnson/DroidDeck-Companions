using BepInEx;
using DeckCore;

namespace HollowDeck;

/// <summary>Shows Hollow Knight on DroidDeck's bottom screen. It changes no charm, stat or save; "open" presses the inventory button.</summary>
[BepInPlugin("cdsretrocorner.hollowknight.hollowdeck", "HollowDeck", "0.1.0")]
public class Plugin : BaseUnityPlugin
{
    void Awake() => Deck.Start(Logger, 27440, new Hollow());
}
