# DM13 HUD adapter candidate (not deployed)

Source: separate worktree `E:/codex-worktrees/cs2-dm13-hud-adapter`, branch `codex/dm13-hud-adapter`, based on `297eb7c` plus the existing reviewed DM13 source changes copied from `E:/tmp/4ill-dm13-ranks` (including IDmCombatEligibility and progressive DM XP). This is a build candidate, not runtime acceptance.

The deployed-style `deploy/dm13/ranks-package.zip` contains legacy RanksApi/Ranks DLLs without `IRanksHudApi` or `PointsChanged`. Loading the new Ranks_Hud against that old Core is unsupported. Do not copy the ordinary Core over DM13: DM activity eligibility, playtime and XP rules are part of the special Core.

Candidate exposes `ranks-core:hud-v1` directly from the special Core. Reads use the live Steam-bound session and DM eligible playtime. Points notifications are emitted from existing ApplyStats and all legacy API writes; Loaded is emitted after database load on the game thread. No new polling/timer is added. Reset remains disabled through this adapter. Existing DM combat capability and progression remain intact. Hits detail capability is absent; the optional hits screen requires its own compatible module.

Use matched shared RanksApi assembly from this candidate with Ranks core and the new HUD. Keep `ExternalPromotion: true` in Ranks_Hud config: Deathmatch remains the single promotion renderer (its existing one-second rank tracker and five-second toast). The HUD preference page already explains that promotions belong to DM. Do not enable a second HUD toast in this configuration. No Deathmatch DLL change is required for this ownership option.

Build: `dotnet build Ranks/Ranks/Ranks.csproj -c Release`. Existing DM CoreChecks: `dotnet run --project Ranks/Ranks/tests/CoreChecks.csproj -c Release`. Both passed 2026-12-01, zero errors and three existing warnings. CoreChecks included 108000 threshold parity cases, DM eligibility/playtime and capped progressive XP, queue isolation and reload/reset ordering. This does not prove native runtime events or VPK loading: that requires the DM LAN fixture with the matched API and HUD binaries.

Before deployment: verify load order/capability registration, actual Read/Loaded/PointsChanged behavior, old IRanksApi compatibility, correct DM XP with four eligible human players, no HUD reset, and exactly one promotion toast. No production service, Workshop package or normal client was modified for this candidate.

## Reproducible compact patches

The HUD change includes only `compatibility/dm13-core-hud-v1.patch` and `compatibility/dm13-deathmatch-promotion-owner.patch`, not a duplicate DM source tree. Run `./tools/check-dm13-patches.ps1` to copy the touched special-Core/Deathmatch files into fresh temporary directories and perform `git apply --check` without changing either checkout. Both checks passed against the existing special source. Patches intentionally require the special Core source, not a clean ordinary Core revision.

Player-issued `css_lr_giveexp`/`css_lr_takeexp` now delegate to `RequestAdjustment`: no mutation runs until the HUD's website curator check and confirmation succeed. With no HUD/guard the player command fails closed. Server console continues the existing direct management path. The old `@css/root` annotation is removed so it cannot substitute for website curator authority.

For full per-player promotion preference support, use both compact patches plus the updated HUD/shared API and set `ExternalPromotion: false`. New `IRanksPromotionOwner` capability states ownership while the HUD is running and enabled, including the player's choice to hide promotion. Deathmatch maintains its previous-rank baseline but closes/suppresses its toast while owned. When HUD is disabled, unloaded or absent, the old DM renderer resumes. When `ExternalPromotion: true`, DM keeps ownership and the HUD does not offer a misleading local preference switch. The Deathmatch candidate compiles with zero warnings/errors; no DLL was deployed. Runtime hotreload/fallback and single-toast behavior remain LAN acceptance cases.


## Isolated native smoke, 2026-12-01

The same private QA game copy was run as a Windows dedicated server with CSS 374 / .NET 10 and one synthetic native controller. The fixture changed a bot controller's fake-client flag, assigned a synthetic Steam ID and seeded its in-memory special Core session/user. No real Steam login or database load was exercised, and no new database service was started. Test XP changes used the legacy IRanksApi event path; preference changes used the production SavePreferences method.

Confirmed: special Core HUD capability, DM eligibility capability, Deathmatch capability and both promotion panel handles were available. With ownership enabled, 9→10 XP opened the HUD handle while the DM handle stayed closed. With the player's promotion preference disabled, 24→25 XP left both handles closed while ownership remained true. DM's timer tracked the new rank in both cases. ActiveHumanCombatOnly remained true, MinPlayers=4; the synthetic DM session existed but eligible playtime and self-combat were false.

Fallback after a real HUD unload was not accepted: CSS rejected the harness command with `Could not unload plugin Ranks_Hud`, so the lifecycle callback was not reached. This does not establish a defect in the ownership hook. No visual single-toast proof, real Steam join or four-human PvP test is claimed. The ordinary GUI test and this synthetic dedicated smoke are separate conditions.

Sanitized evidence: `docs/measurements/ranks-hud-dm13-native-smoke-20261201.json`. Raw logs, helper source and candidate binaries remain outside the repository in `E:/tmp/ranks-dm13-native-20261201`. The dedicated process was stopped, its port released, ordinary DLLs/shared API/config/HudQa restored, and candidate plugins/config/preferences removed from the runtime mount. The parent-owned HTTP fixture was left for the parent to stop.
