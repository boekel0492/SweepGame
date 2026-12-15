using Sweep.Networking;
using Sweep.UI.Core;
using UnityEngine.UIElements;

namespace Sweep.UI.Gameplay
{
    /// <summary>Phase 1 stand-in for the game world: proves the join flow end to end. Esc or the button returns to the menu.</summary>
    public sealed class GameplayPlaceholderController : SceneUIController
    {
        protected override void Build(VisualElement root)
        {
            var server = (Game?.Connection as PlaceholderConnectionService)?.CurrentServer;
            root.Require<Label>("server").text = server != null
                ? $"Connected to {server.Name.Replace("[PLACEHOLDER] ", "")} (placeholder, no network)."
                : "No server (scene opened directly).";
            root.Require<Button>("leave").clicked += Leave;
        }

        protected override bool OnBack()
        {
            Leave();
            return true;
        }

        void Leave() => Game?.Connection.Disconnect();
    }
}
