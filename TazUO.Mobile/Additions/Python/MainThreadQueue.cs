// MobileUO: hides TazUO's MainThreadQueue from its scripting code only. There, an error in a call that a script makes, such
// as API.FindLayer(None), would surface in the game itself, which then goes back to the login screen. Here it goes back to
// the script that made the call.

// Code elsewhere that also uses the scripting namespace keeps TazUO's own
global using MainThreadQueue = ClassicUO.Game.Managers.MainThreadQueue;

using System;
using System.Threading;
using ClassicUO.Game;
using ClassicUO.Game.Data;
using ClassicUO.Game.Managers;
using ClassicUO.Utility.Logging;
using Real = ClassicUO.Game.Managers.MainThreadQueue;

namespace ClassicUO.LegionScripting
{
    internal static class MainThreadQueue
    {
        public static bool IsMainThread => Real.IsMainThread;

        public static void EnqueueAction(Action action, CancellationToken? token = null) => Real.EnqueueAction(action, token);

        public static T BubblingInvokeOnMainThread<T>(Func<T> work, CancellationToken? token = null) => Real.BubblingInvokeOnMainThread(work, token);

        public static void BubblingInvokeOnMainThread(Action work, CancellationToken? token = null) => Real.BubblingInvokeOnMainThread(work, token);

        /// <summary>Waits for the result, as TazUO's does. A script that is being stopped gets the default.</summary>
        public static T InvokeOnMainThread<T>(Func<T> work, CancellationToken? token = null)
        {
            try
            {
                return Real.BubblingInvokeOnMainThread(work, token);
            }
            catch (OperationCanceledException) when (token?.IsCancellationRequested == true)
            {
                return default;
            }
            catch (ThreadInterruptedException)
            {
                return default;
            }
        }

        /// <summary>Doesn't wait, as TazUO's doesn't, so the script has moved on when something goes wrong. The player is told instead.</summary>
        public static void InvokeOnMainThread(Action work, CancellationToken? token = null)
        {
            if (Real.IsMainThread)
                Real.InvokeOnMainThread(work, token);
            else
                Real.EnqueueAction(() => Try(work), token);
        }

        private static void Try(Action work)
        {
            try
            {
                work();
            }
            catch (Exception e)
            {
                Log.Error("Something a script asked for failed: " + e);
                GameActions.Print(World.Instance, "Something a script asked for failed: " + e.Message, Constants.HUE_ERROR);
            }
        }
    }
}
