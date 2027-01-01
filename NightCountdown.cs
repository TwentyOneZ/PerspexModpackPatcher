using System.Collections.Generic;

namespace PerspexModpackPatcher;

// Rules of the wait before the night is skipped. Does not depend on the game.
internal sealed class NightCountdown
{
    internal const float Seconds = 10f, VetoSeconds = 30f;
    internal const int VetoesPerNight = 3;
    private const float Tolerance = 0.5f; // the game checks the beds every 2 seconds, not exactly

    internal enum Step { Wait, Count, Cancel, Skip }

    private readonly Dictionary<long, int> vetoes = new();
    private float end, vetoEnd;

    internal bool Running { get; private set; }
    internal float Remaining(float now) => end - now;
    internal int VetoesLeft(long player) => VetoesPerNight - (vetoes.TryGetValue(player, out var used) ? used : 0);

    internal void NewDay()
    {
        Running = false;
        vetoEnd = 0f;
        vetoes.Clear();
    }

    internal Step Check(bool enoughInBed, bool everyoneInBed, float now)
    {
        if (!enoughInBed)
        {
            if (!Running) return Step.Wait;
            Running = false;
            return Step.Cancel;
        }
        if (everyoneInBed)
        {
            Running = false;
            return Step.Skip;
        }
        if (now < vetoEnd) return Step.Wait;
        if (!Running)
        {
            Running = true;
            end = now + Seconds;
        }
        if (Remaining(now) > Tolerance) return Step.Count;
        Running = false;
        return Step.Skip;
    }

    internal bool Veto(long player, float now)
    {
        if (!Running || VetoesLeft(player) <= 0) return false;
        vetoes[player] = VetoesPerNight - VetoesLeft(player) + 1;
        Running = false;
        vetoEnd = now + VetoSeconds;
        return true;
    }
}
