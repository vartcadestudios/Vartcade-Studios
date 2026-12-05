#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using TDTS.Networking;
using TDTS.Managers;
using TDTS.UI;
internal class VartcadeLocalGuest : MonoBehaviour
{
    string dir, nameBefore;
    bool hadName;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Launch()
    {
        if(!Environment.GetCommandLineArgs().Contains("-vartcadeLocalGuestTest")) return;
        var go=new GameObject("Private room playtest"); DontDestroyOnLoad(go); go.AddComponent<VartcadeLocalGuest>();
    }
    void Note(string msg)=>File.AppendAllText(Path.Combine(dir,"guest.progress"),msg+"\n");
    IEnumerator Start()
    {
        dir=Directory.GetParent(Application.dataPath).FullName;
        hadName=PlayerPrefs.HasKey("TDTS.PlayerName"); nameBefore=SessionManager.SavedPlayerName;
        Application.runInBackground=true;
        Note("Standalone booted scene "+SceneManager.GetActiveScene().name);
        SceneManager.LoadScene("Lobby"); yield return null; yield return null;
        double end=Time.realtimeSinceStartupAsDouble+180;
        string code=Path.Combine(dir,"private.code");
        while(!File.Exists(code)&&Time.realtimeSinceStartupAsDouble<end)yield return null;
        if(!File.Exists(code)){Note("No private test room");Application.Quit();yield break;}
        var s=SessionManager.GetOrCreate();
        var join=s.JoinAsync(File.ReadAllText(code).Trim(),"PlaytestGuest");
        while(!join.IsCompleted)yield return null;
        if(join.IsFaulted||!join.Result){Note("Guest join failed");Application.Quit();yield break;}
        Note("Joined private table");var ready=s.SetReadyAsync(true);while(!ready.IsCompleted)yield return null;
        Note("Ready saved");end=Time.realtimeSinceStartupAsDouble+100;
        while(Time.realtimeSinceStartupAsDouble<end && ClientGameView.Instance?.LocalPlayer==null)yield return null;
        var v=ClientGameView.Instance;
        if(v && v.LocalPlayer!=null){
            Note("Guest snapshot seats="+v.Players.Count+" own hand="+v.LocalPlayer.hand.Count+" phase order="+v.PhaseTurnOrder.Count);
            NetworkGameBridge.Instance.ChatRpc(0);
            end=Time.realtimeSinceStartupAsDouble+55;
            bool answered=false;
            while(Time.realtimeSinceStartupAsDouble<end){
                if(v.HasPendingTrade && v.TradeTo==v.LocalPlayer && !answered){
                    Note("Trade front="+v.OfferedCard?.FrontName);v.AnswerTradeForLocalPlayer(true);answered=true;
                }
                if(v.IsLocalTurn && !v.HasPendingTrade && v.CurrentState==GameState.DayPhase){v.DrawForLocalPlayer();yield return new WaitForSecondsRealtime(0.9f);if(!v.IsLocalTurn){Note("Guest draw advanced turn");break;}}
                yield return null;
            }
        }else Note("Guest never received a playable snapshot");
        var leave=s.LeaveAsync();while(!leave.IsCompleted)yield return null;
        Note("Guest left");Application.Quit();
    }
    void OnApplicationQuit(){if(hadName)SessionManager.SavedPlayerName=nameBefore;else PlayerPrefs.DeleteKey("TDTS.PlayerName");PlayerPrefs.Save();}
}
#endif
