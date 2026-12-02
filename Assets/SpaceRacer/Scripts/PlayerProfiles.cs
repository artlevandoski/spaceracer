using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Board.Core;
using Board.Session;
using UnityEngine;

namespace SpaceRacer
{
    public sealed class Profile
    {
        public string id;
        public string name;
        public bool guest;
        public BoardSessionPlayer player;
    }

    /// <summary>
    /// "Playing as" profile tracking, ported from the web build. On Board it follows the session's
    /// human players and opens the Board player picker; elsewhere it offers three preview profiles.
    /// </summary>
    public sealed class PlayerProfiles
    {
        const string kPrefsKey = "space-racer.previewProfile";

        public static readonly Profile[] Preview =
            new[] { "Ada", "Ben", "Cleo" }
                .Select(n => new Profile { id = $"preview-{n.ToLowerInvariant()}", name = n })
                .ToArray();

        readonly Func<bool> m_OnDevice;

        public Profile current { get; private set; }
        public bool known { get; private set; }
        public bool picking { get; private set; }
        public int version { get; private set; }

        public PlayerProfiles(Func<bool> onDevice)
        {
            m_OnDevice = onDevice;
        }

        static BoardSessionPlayer[] Humans() =>
            (BoardSession.players ?? Array.Empty<BoardSessionPlayer>())
                .Where(p => p != null && p.type != BoardPlayerType.AI)
                .ToArray();

        static Profile FromPlayer(BoardSessionPlayer p) => new Profile
        {
            id = p.playerId,
            name = string.IsNullOrEmpty(p.name) ? "Player" : p.name,
            guest = p.type != BoardPlayerType.Profile,
            player = p,
        };

        public void Poll()
        {
            if (!m_OnDevice())
            {
                if (!known)
                {
                    known = true;
                    Set(Remembered());
                }
                return;
            }

            if (picking) return;
            try
            {
                var players = Humans();
                var active = BoardSession.activeProfile;
                var n = players.FirstOrDefault(o => o.playerId == current?.id)
                        ?? players.FirstOrDefault(o => active != null && o.playerId == active.playerId)
                        ?? players.FirstOrDefault();
                known = true;
                if (n?.playerId != current?.id || n?.name != current?.name)
                {
                    Set(n != null ? FromPlayer(n) : null);
                }
            }
            catch (Exception)
            {
                // Services not ready yet; try again on the next poll.
            }
        }

        public async Task Pick()
        {
            if (!m_OnDevice() || picking) return;
            picking = true;
            version++;
            try
            {
                var before = new HashSet<string>(Humans().Select(a => a.playerId));
                int? sessionId = current?.player?.sessionId;
                var existing = sessionId.HasValue
                    ? Humans().FirstOrDefault(a => a.sessionId == sessionId.Value)
                    : null;

                bool picked = existing != null
                    ? await BoardSession.PresentReplacePlayerSelector(existing)
                    : await BoardSession.PresentAddPlayerSelector();

                if (picked)
                {
                    var a = Humans();
                    var l = a.FirstOrDefault(h => !before.Contains(h.playerId))
                            ?? a.FirstOrDefault(h => sessionId.HasValue && h.sessionId == sessionId.Value)
                            ?? a.FirstOrDefault();
                    if (l != null) Set(FromPlayer(l));
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[space-racer] player picker: {e}");
            }
            finally
            {
                picking = false;
                version++;
            }
        }

        public void Choose(string id)
        {
            var e = Preview.FirstOrDefault(i => i.id == id);
            if (e == null || m_OnDevice()) return;
            PlayerPrefs.SetString(kPrefsKey, id);
            PlayerPrefs.Save();
            Set(e);
        }

        Profile Remembered()
        {
            var id = PlayerPrefs.GetString(kPrefsKey, null);
            return Preview.FirstOrDefault(t => t.id == id) ?? Preview[0];
        }

        void Set(Profile p)
        {
            current = p;
            version++;
        }
    }
}
