using System;

bool live = Array.IndexOf(args, "--live") >= 0;
ScoreSaberChecks.Run(live);
BeatLeaderChecks.Run(live);
PersonalBestChecks.Run();
AccSaberChecks.Run(live);
HudChecks.Run();
CustomCounterChecks.Run();
