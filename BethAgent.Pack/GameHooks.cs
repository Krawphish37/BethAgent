using System;

namespace BethAgent
{
    /// <summary>
    /// What this pack's program tells the shared code (BethAgent.Host) about its game when it starts: the game's name,
    /// its main plugin, how to find its Data folder, and the add-ons line for Service status. The shared code has
    /// nothing of Mutagen and no game in it, so it asks through these.
    /// </summary>
    static class GameHooks
    {
        static bool _done;

        public static void Install()
        {
            if (_done) return;
            _done = true;
            Home.GameName = GameInfo.Name;
            Home.GameShort = GameInfo.Pack;
            Home.MainPlugin = GameInfo.MainPlugin;
            Home.LocateDataFolder = () =>
                Mutagen.Bethesda.Installs.GameLocations.TryGetDataFolder(GameInfo.Release, out var located) ? located.Path : null;
            Service.ServiceHost.AddOnSummary = Extensions.Summary;
        }
    }
}
