using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TDTS.Data;
using TDTS.Managers;
using TDTS.Networking;
using TDTS.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

[InitializeOnLoad]
internal static class VartcadeLocalPlaytest
{
    const string Report = "Library/VartcadeLocalPlaytest.log";
    const string Requested = "Vartcade.LocalPlaytest.Requested";

    [MenuItem("TDTS/Run Automated Playtest")]
    static void StartPlaytest()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        SessionState.SetBool(Requested, true);
        EditorApplication.isPlaying = true;
    }
    static IEnumerator run;
    static int lastFrame;
    static double next;
    static string profile, profileData;
    static int cans, tutorial;
    static bool hadProfile, hadCans, hadTutorial;
    static readonly HashSet<string> errors = new HashSet<string>();
    static VartcadeLocalPlaytest()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                if (!SessionState.GetBool(Requested, false)) return;
                SessionState.EraseBool(Requested);
                profile = string.IsNullOrEmpty(PlayerProfile.Account) ? "profile.v1" : "profile.v1." + PlayerProfile.Account.ToLowerInvariant();
                hadProfile = PlayerPrefs.HasKey(profile); profileData = PlayerPrefs.GetString(profile);
                hadCans = PlayerPrefs.HasKey("TDTS.Cans"); cans = PlayerPrefs.GetInt("TDTS.Cans");
                hadTutorial = PlayerPrefs.HasKey("menu.tutorialSeen"); tutorial = PlayerPrefs.GetInt("menu.tutorialSeen");
                File.WriteAllText(Report, "Entered Play Mode\n");
                Application.logMessageReceived += Log;
                errors.Clear(); run = Run(); next = Now + 2;
            }
            if (state == PlayModeStateChange.ExitingPlayMode && profile != null)
            {
                Application.logMessageReceived -= Log;
                if (hadProfile) PlayerPrefs.SetString(profile,profileData); else PlayerPrefs.DeleteKey(profile);
                if (hadCans) PlayerPrefs.SetInt("TDTS.Cans",cans); else PlayerPrefs.DeleteKey("TDTS.Cans");
                if (hadTutorial) PlayerPrefs.SetInt("menu.tutorialSeen",tutorial); else PlayerPrefs.DeleteKey("menu.tutorialSeen");
                PlayerPrefs.Save(); run = null; profile = null; Note("Exited Play Mode; restored test statistics and currency.");
            }
            if (state == PlayModeStateChange.EnteredEditMode) SessionState.EraseBool(Requested);
        };
        EditorApplication.update += Tick;
    }
    static double Now => EditorApplication.timeSinceStartup;
    static void Note(string message) => File.AppendAllText(Report, DateTime.Now.ToString("HH:mm:ss") + " " + message + "\n");
    static void Log(string line, string stack, LogType type)
    {
        if ((type == LogType.Error || type == LogType.Exception || type == LogType.Assert || type == LogType.Warning) && errors.Add(line))
            Note(type + " " + line + (type == LogType.Exception ? "\n" + string.Join("\n", stack.Split('\n').Take(4)) : ""));
    }
    static void Tick()
    {
        if (run == null || !Application.isPlaying || Now < next || lastFrame == Time.frameCount) return;
        lastFrame = Time.frameCount;
        try
        {
            if (run.MoveNext()) { next = Now + Convert.ToDouble(run.Current); return; }
        }
        catch(Exception e) { Note("TEST STOPPED " + e); }
        run = null; EditorApplication.isPlaying = false;
    }
    static Button Find(string name) => Object.FindObjectsByType<Button>(FindObjectsInactive.Exclude).FirstOrDefault(b => b.name == name && b.IsInteractable())
        ?? Object.FindObjectsByType<Button>(FindObjectsInactive.Exclude).FirstOrDefault(b=>b.IsInteractable() && b.GetComponentsInChildren<TMP_Text>().Any(t=>t.text == name));
    static bool Click(string name)
    {
        var b = Find(name);
        if (!b) { Note("MISSING control " + name); return false; }
        Canvas.ForceUpdateCanvases();
        var rect = (RectTransform)b.transform;
        var canvas = b.GetComponentInParent<Canvas>().rootCanvas;
        var point = RectTransformUtility.WorldToScreenPoint(canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera, rect.TransformPoint(rect.rect.center));
        var ev = new PointerEventData(EventSystem.current){position=point,button=PointerEventData.InputButton.Left};
        var hits = new List<RaycastResult>(); EventSystem.current.RaycastAll(ev,hits);
        if (hits.Count > 0 && hits[0].gameObject.GetComponentInParent<Button>() == b)
        {
            ExecuteEvents.ExecuteHierarchy(hits[0].gameObject,ev,ExecuteEvents.pointerClickHandler);
            Note("Clicked " + name);
        }
        else { Note("CENTER BLOCKED " + name + " by " + (hits.Count>0 ? hits[0].gameObject.name : "no target") + "; invoked callback"); b.onClick.Invoke(); }
        return true;
    }
    static void Require(bool ok,string message) { if (!ok) throw new Exception(message); }
    static IEnumerator Run()
    {
        if(SceneManager.GetActiveScene().name == "Game") {
            Require(GameManager.Instance && GameManager.Instance.Players.Count >= 4, "No active table on startup");
            Note("Initial Game scene dealt "+ GameManager.Instance.Players.Count + " seats");
            PauseManager.Instance.TogglePause(); yield return 0.7;
            Require(PauseManager.Instance.IsPaused && Time.timeScale == 0, "Offline pause failed");
            Click("Resume"); yield return 0.3;
            Require(!PauseManager.Instance.IsPaused && Time.timeScale == 1, "Resume failed");
            PauseManager.Instance.TogglePause(); yield return 0.4; Click("Quit to menu"); yield return 1.5;
        }
        Require(SceneManager.GetActiveScene().name == "MainMenu","Main menu did not load");
        foreach(string button in new[]{"TUTORIAL","Next  ›","Got it","SETTINGS","Done","PROFILE","Done","CREDITS","Done","DRESS UP","‹ BACK","CARDS","Backs","Fronts","Shuffle","Menu","PLAY ONLINE"})
        { Click(button); yield return 0.65; }
        Require(SceneManager.GetActiveScene().name=="Lobby","Lobby failed to load"); Click("JOIN"); yield return 0.4;
        Note("Lobby blank-code response: " + (Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Exclude).FirstOrDefault(t=>t.name=="Status")?.text));
        Click("‹ MENU"); yield return 1.2; Click("PLAY VS BOTS"); yield return 1.6;
        var gm = GameManager.Instance; Require(gm && gm.Players.Count >= 4,"Bots match did not start");
        int gamesBefore=PlayerProfile.Current.gamesPlayed;
        var local = gm.LocalPlayer;
        double deadline=Now+210; int day=0, peeks=0, draws=0, steals=0, swaps=0, trades=0, accepts=0, nightCards=0;
        int lastOffer=-1;
        while(gm.CurrentState!=GameState.Sundown && Now<deadline)
        {
            if(day!=gm.CurrentDay){day=gm.CurrentDay;Note("Day "+day+"; seats "+gm.Players.Count+"; rondo "+gm.TodaysRondo);}
            Time.timeScale=8;
            if(gm.HasPendingTrade) {if(gm.TradeTo==local){gm.AnswerTradeForLocalPlayer(true);accepts++;}}
            else if(gm.IsLocalTurn)
            {
                var other=gm.Players.Where(p=>p!=local && p.hand.Count>0).OrderByDescending(p=>p.hand.Count).FirstOrDefault();
                if(gm.InNightPause) gm.PassForLocalPlayer();
                else if(gm.CurrentState==GameState.DayPhase)
                {
                    if(other!=null && local.hand.Count>0 && (gm.CurrentDay==2 || gm.CurrentDayRule==DayRule.TradingOnly) && lastOffer!=gm.TurnNumber)
                    {if(gm.OfferTrade(local,0,other,0)){trades++;lastOffer=gm.TurnNumber;}}
                    else if(gm.CurrentDayRule!=DayRule.TradingOnly && gm.DrawCard(local)) draws++;
                    else if(other!=null && local.hand.Count>0) gm.OfferTrade(local,0,other,0);
                }
                else
                {
                    int i=local.hand.FindIndex(c=>!c.peeked);
                    if(i>=0){int a=gm.ActionsLeft;Require(gm.PeekCard(local,i) && gm.ActionsLeft==a,"Free peek failed");peeks++;}
                    else if((i=local.hand.FindIndex(c=>c.HasNightBack && c.peeked))>=0 && gm.PlayCard(local,i,other)) nightCards++;
                    else if(other!=null && local.hand.Count>0 && day%2==0 && gm.SwapWith(local,0,other,0)) swaps++;
                    else if(other!=null && gm.StealFrom(local,other,0)) steals++;
                }
            }
            yield return 0.09;
        }
        Time.timeScale=1;
        Require(gm.CurrentState==GameState.Sundown,"Match stalled on day "+day+" seat "+gm.ActivePlayer?.playerName);
        Require(PlayerProfile.Current.gamesPlayed==gamesBefore+1,"Result was not recorded once");
        Require(gm.BunkerSeated<=gm.BunkerCapacity,"Bunker over capacity");
        Note($"SUNDOWN day {gm.CurrentDay}, bunker {gm.BunkerSeated}/{gm.BunkerCapacity}, draws {draws}, free peeks {peeks}, steals {steals}, swaps {swaps}, Night cards {nightCards}, trades offered {trades}, accepted {accepts}. Result recorded.");
        deadline=Now+90;
        while(!Find("MAIN MENU") && Now<deadline){if(Find("Skip")) Click("Skip"); yield return 1.0;}
        Require(Click("MAIN MENU"),"Missing results menu button"); yield return 1.2;
        Require(SceneManager.GetActiveScene().name=="MainMenu","Could not leave results");
        Note("COMPLETE: returned from results to main menu");
    }
}
