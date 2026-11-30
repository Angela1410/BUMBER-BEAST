# Turning on the online mode (free)

The ONLINE tab (leaderboards for each difficulty, the daily World Raid and teams) uses a free
Firebase Realtime Database. The free Spark plan does not ask for a card.

Until this is set up the game plays over the **same Wi-Fi** (v1.8): phones and PCs on one Wi-Fi or
phone hotspot find each other and share the leaderboards, teams and World Raid. One device keeps the
data (a PC if one is open, otherwise the first phone). If they don't find each other (some Wi-Fi
blocks it), type the PC's address (shown in its TEAM tab) into the phone's TEAM tab and tap CONNECT.
The first time, Windows asks whether BUMPER BEASTS may use the network: tick BOTH "Private networks"
and "Public networks", then Allow (home Wi-Fi is often set as Public, and with only Private ticked
the phone can't reach the PC). Already clicked it the other way? Windows Security > Firewall &
network protection > Allow an app through firewall > BUMPER BEASTS: tick Private and Public.

With Firebase set up, everyone plays together over the internet instead, on any network.

## Steps

1. Open https://console.firebase.google.com, sign in with a Google account and click
   **Create a project**. Any name works. Google Analytics can stay off.
2. **Build > Authentication > Get started > Sign-in method**: turn on **Anonymous** and save.
   Players never make an account; each phone gets its own player id.
3. **Build > Realtime Database > Create database**: pick the location closest to you and start in
   **locked mode**.
4. Open the database's **Rules** tab, replace everything with the contents of
   `database.rules.json` (this folder) and click **Publish**.
5. Copy the database address from the **Data** tab. It looks like
   `https://your-project-default-rtdb.asia-southeast1.firebasedatabase.app`.
6. Find the **Web API key**: gear icon > **Project settings** > **General**. If no key shows up,
   click the `</>` button there to add a web app; its config shows `apiKey`.
7. Put both values in `Assets/Resources/OnlineConfig.json`:

   ```json
   { "apiKey": "AIza...", "databaseUrl": "https://your-project-default-rtdb.asia-southeast1.firebasedatabase.app" }
   ```

8. Build the game again (Windows and Android). Every copy built with that file plays on the same
   leaderboards and hits the same raid boss.

## Notes

- The API key only names the project; it is not a password. The rules keep the data safe: each
  player can only write their own leaderboard row, raid damage can only go up, and only a team's
  owner can rename or delete the team.
- The free plan allows 100 players online at the same time and 1 GB of data, far more than this
  game uses.
- To start the raid totals and leaderboards over, delete the `raids` or `leaderboards` node in the
  **Data** tab.
- Profile photos (PLAYER PROFILE > UPLOAD PHOTO) are shared as a small 96 px picture under
  `pictures/<player id>`, so other players see them on the ranks. Delete a node there to remove one.
- PARTY RAIDS (v1.9, ONLINE > WORLD RAID > PLAY TOGETHER): up to 4 players fight the raid boss
  together, live. Each party is a small room under `live/<code>` (who is in it, their aim and their
  Beast's flight a few times a second) and an entry under `lobby/<code>` while it waits for players.
  The game streams the room (no SDK needed). A raid of 4 players downloads roughly 15-20 MB per player
  per hour, so the free plan's 10 GB a month is a few hundred hours of party raids. Rooms are deleted
  when the last player leaves; old `lobby` entries are tidied away by the game.
- When Firebase is not set up, party raids still work for players on the same Wi-Fi (the home device
  keeps the rooms in memory).
