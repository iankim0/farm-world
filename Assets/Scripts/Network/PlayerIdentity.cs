using System;
using System.Text.RegularExpressions;
using Unity.Services.Authentication;
using Unity.Services.Core;
using UnityEngine;

// Signs this game into Unity Authentication and exposes a permanent PlayerId.
// The same computer (and profile) gets the same PlayerId every session.
public class PlayerIdentity : MonoBehaviour
{
    public enum Status
    {
        NotStarted,
        SigningIn,
        SignedIn,
        Failed
    }

    public static string PlayerId { get; private set; }
    public static string Profile { get; private set; }
    public static Status CurrentStatus { get; private set; }
    public static string Error { get; private set; }

    private async void Start()
    {
        if (CurrentStatus == Status.SigningIn || CurrentStatus == Status.SignedIn) return;

        CurrentStatus = Status.SigningIn;
        Profile = GetProfileName();

        try
        {
            var options = new InitializationOptions().SetProfile(Profile);
            await UnityServices.InitializeAsync(options);

            if (!AuthenticationService.Instance.IsSignedIn)
                await AuthenticationService.Instance.SignInAnonymouslyAsync();

            PlayerId = AuthenticationService.Instance.PlayerId;
            CurrentStatus = Status.SignedIn;
            Debug.Log($"[Identity] Signed in as {PlayerId} (profile '{Profile}')");
        }
        catch (Exception e)
        {
            Error = e.Message;
            CurrentStatus = Status.Failed;
            Debug.LogError($"[Identity] Sign in failed: {e.Message}\n" +
                           "Check that the project is linked to a Unity Cloud project (Edit > Project Settings > Services).");
        }
    }

    // Each profile is a separate saved sign in on this computer.
    //  1. A "-profile <name>" launch argument wins (handy for running two builds on one computer).
    //  2. In the editor, each Multiplayer Play Mode window uses its own name ("Player 2", ...),
    //     so two windows sign in as two different players.
    //  3. Otherwise the normal default profile.
    private static string GetProfileName()
    {
        string[] args = Environment.GetCommandLineArgs();

        string fromArgs = ReadArgument(args, "-profile");
        if (fromArgs != null) return Sanitize(fromArgs);

#if UNITY_EDITOR
        string playModeName = ReadArgument(args, "-name");
        if (playModeName != null) return Sanitize(playModeName);
        return "MainEditor";
#else
        return "default";
#endif
    }

    private static string ReadArgument(string[] args, string name)
    {
        int index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    // Profiles may only use letters, digits, '-' and '_', up to 30 characters.
    private static string Sanitize(string raw)
    {
        string clean = Regex.Replace(raw, "[^a-zA-Z0-9_-]", "");
        if (clean.Length > 30) clean = clean.Substring(0, 30);
        return clean.Length > 0 ? clean : "default";
    }
}
