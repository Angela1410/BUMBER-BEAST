# Turning on the online mode (free)

The ONLINE tab (leaderboards for each difficulty, the daily World Raid and teams) uses a free
Firebase Realtime Database. The free Spark plan does not ask for a card.

Until this is set up the game runs in **local test mode**: the menus work, but nothing is shared
between phones.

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
