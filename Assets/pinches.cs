using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using KModkit;
using System.Text.RegularExpressions;
using rnd = UnityEngine.Random;

public class pinches : MonoBehaviour
{
    public new KMAudio audio;
    public KMBombInfo bomb;
    public KMNeedyModule module;

    public KMSelectable[] buttons;
    public Renderer[] buttonRenders;
    public Transform allButtons;
    public Color[] catAColors;
    public Color[] catBColors;
    public Color[] catCColors;
    public Color[] catDColors;
    public Color black;
    private Color[][] allColors;
    private Transform[] highlights;

    private string lastModule;
    private int[] categoryScores = new int[4];
    private int[] pinchCategoryIndices = new int[20];
    private int[] pinchColorIndices = new int[20];
    private int[] possibleSolution;
    private List<int> pressedPinches = new List<int>();
    private int currentPinch = -1;

    private static readonly string[] categoryLetters = new string[] { "AEIMQUY", "BFJNRVZ", "CGKOSW", "DHLPTX" };
    private static readonly float downPosition = -.0089f;

    private bool active;
    private bool bombSolved;
    private static int moduleIdCounter = 1;
    private int moduleId;

    private void Awake()
    {
        moduleId = moduleIdCounter++;
        module.OnNeedyActivation += OnNeedyActivation;
        module.OnNeedyDeactivation += OnNeedyDeactivation;
        module.OnTimerExpired += OnTimerExpired;
        bomb.OnBombExploded += delegate () { bombSolved = true; };
        bomb.OnBombSolved += delegate () { bombSolved = true; };
        allColors = new Color[][] { catAColors, catBColors, catCColors, catDColors };
        highlights = buttons.Select(b => b.transform.Find("hl")).Select(hl => hl.transform).ToArray();
        foreach (KMSelectable button in buttons)
          button.OnInteract += delegate () { PressButton(button); return false; };
    }

    private void Start()
    {
        Debug.LogFormat("[Pinches #{0}] Needy initiated.", moduleId);
    }

    protected void OnNeedyActivation()
    {
        active = true;
        Debug.LogFormat("[Pinches #{0}] Activation!", moduleId);
        var nameUsed = bomb.GetSolvedModuleNames().Count() == 0 ? "PINCHES" : bomb.GetSolvedModuleNames().Last().ToUpperInvariant().Where(ch => "ABCDEFGHIJKLMNOPQRSTUVWXYZ".Contains(ch)).Join("");
        if (nameUsed == lastModule)
        {
          categoryScores = categoryScores.Skip(2).Concat(categoryScores.Take(2)).ToArray();
          Debug.LogFormat("[Pinches #{0}] Last solved module name is the same as before. Shifting category scores to the right.", moduleId);
        }
        else
        {
          Debug.LogFormat("[Pinches #{0}] Using module name {1}.", moduleId, nameUsed);
          foreach (char ch in nameUsed)
            categoryScores[Array.IndexOf(categoryLetters, categoryLetters.First(s => s.Contains(ch)))]++;
          categoryScores.Select(x => x %= 5);
        }
        lastModule = nameUsed;
        Debug.LogFormat("[Pinches #{0}] Category scores: {1}", moduleId, categoryScores.Join(", "));
        if (!(categoryScores.Sum() >= 4))
          for (int i = 0; i < 4; i++)
            if (categoryScores[i] == 0)
              categoryScores[i]++;
        var totalMoves = categoryScores.Sum();
        tryAgain:
        possibleSolution = Enumerable.Repeat(-1, totalMoves).ToArray();
        var currentPosition = 15 + rnd.Range(0, 5);
        possibleSolution[0] = currentPosition;
        for (int i = 1; i < totalMoves; i++)
        {
          var possibleMoves = AdjacentPinches(currentPosition);
          possibleMoves = possibleMoves.Where(x => !possibleSolution.Contains(x)).ToList();
          currentPosition = possibleMoves.PickRandom();
          possibleSolution[i] = currentPosition;
        }
        if (possibleSolution.Last() / 5 != 0)
          goto tryAgain;
        Debug.LogFormat("[Pinches #{0}] Possible solution: {1}", moduleId, possibleSolution.Select(x => "ABCDE"[x % 5] + (x / 5 + 1).ToString()).Join(", "));
        var colorsToGive = categoryScores.ToArray();
        for (int i = 0; i < 20; i++)
        {
          pinchColorIndices[i] = rnd.Range(0, 3);
          if (possibleSolution.Contains(i))
          {
            var ix = rnd.Range(0, 4);
            while (colorsToGive[ix] == 0)
              ix = (ix + 1) % 4;
            pinchCategoryIndices[i] = ix;
            colorsToGive[ix]--;
          }
          else
            pinchCategoryIndices[i] = rnd.Range(0, 4);
          buttonRenders[i].material.color = allColors[pinchCategoryIndices[i]][pinchColorIndices[i]];
        }
        StartCoroutine(MovePinches(false));
    }

    protected void OnNeedyDeactivation()
    {
        active = false;
        pressedPinches.Clear();
        currentPinch = -1;
        StartCoroutine(MovePinches(true));
    }

    protected void OnTimerExpired()
    {
        if (active)
        {
            Debug.LogFormat("[Pinches #{0}] You couldn't climb the module in time. Strike!", moduleId);
            module.OnStrike();
            OnNeedyDeactivation();
        }
    }

    private void PressButton(KMSelectable button)
    {
      button.AddInteractionPunch(.5f);
      audio.PlayGameSoundAtTransform(KMSoundOverride.SoundEffect.ButtonPress, button.transform);
        if (!active)
            return;
      var ix = Array.IndexOf(buttons, button);
      pressedPinches.Add(ix);
      buttonRenders[ix].material.color = Color.black;
      if (currentPinch == -1)
      {
        if (ix / 5 != 3)
        {
          Debug.LogFormat("[Pinches #{0}] You attempted to start your climb at a pinch that wasn't at the bottom. Strike!", moduleId);
          ResetActivation();
        }
        else
          currentPinch = ix;
      }
      else
      {
        var categoryCheck = categoryScores.Select((x, i) => new { value = x, index = i }).Where(x => x.value < pressedPinches.Count(xx => pinchCategoryIndices[xx] == x.index));
        if (!AdjacentPinches(currentPinch).Contains(ix))
        {
          Debug.LogFormat("[Pinches #{0}] You tried to grab onto a pinch that was out of reach. Strike!", moduleId);
          ResetActivation();
        }
        else if (categoryCheck.Any())
        {
          Debug.LogFormat("[Pinches #{0}] You used more colors out of category {1} than you were allowed. Strike!", moduleId, "ABCD"[categoryCheck.First().index]);
          ResetActivation();
        }
        else if (categoryScores.Select((x, i) => new {value = x, index = i}).Count(x => x.value == pressedPinches.Count(xx => pinchCategoryIndices[xx] == x.index)) == 4)
        {
          if (ix / 5 != 0)
          {
            Debug.LogFormat("[Pinches #{0}] You climbed using the correct colors, but didn't reach the top. Strike!", moduleId);
            ResetActivation();
          }
          else
          {
            Debug.LogFormat("[Pinches #{0}] You reached the top!", moduleId);
            module.OnPass();
            OnNeedyDeactivation();
          }
        }
        else
          currentPinch = ix;
      }
    }

    private void ResetActivation()
    {
      module.HandleStrike();
      pressedPinches.Clear();
      currentPinch = -1;
      for (int i = 0; i < 20; i++)
        buttonRenders[i].material.color = allColors[pinchCategoryIndices[i]][pinchColorIndices[i]];
    }

    private List<int> AdjacentPinches(int ix)
    {
      if (ix == -1)
        return null;
      var l = new List<int>();
      if (ix / 5 != 0)
        l.Add(ix - 5);
      if (ix / 5 != 3)
        l.Add(ix + 5);
      if (ix % 5 != 0)
        l.Add(ix - 1);
      if (ix % 5 != 4)
        l.Add(ix + 1);
      if (ix / 5 != 0 && ix % 5 != 0)
        l.Add(ix - 6);
      if (ix / 5 != 0 && ix % 5 != 4)
        l.Add(ix - 4);
      if (ix / 5 != 3 && ix % 5 != 0)
        l.Add(ix + 4);
      if (ix / 5 != 3 && ix % 5 != 4)
        l.Add(ix + 6);
      return l;
    }

    private IEnumerator MovePinches(bool down)
    {
      var elapsed = 0f;
      var duration = .25f;
      while (elapsed < duration)
      {
        allButtons.localPosition = new Vector3(0f, Mathf.Lerp(down ? 0f : downPosition, down ? downPosition : 0f, elapsed / duration), -.0033f);
        yield return null;
        elapsed += Time.deltaTime;
      }
      allButtons.localPosition = new Vector3(0f, down ? downPosition : 0f, -.0033f);
      foreach (Transform hl in highlights)
        hl.localPosition = new Vector3(0f, .222f, 0f);
    }

    // Twitch Plays
#pragma warning disable 414
    private readonly string TwitchHelpMessage = "!{0} <A/B/C/D/E><1/2/3/4> [Selects the specified pinch, chainable with spaces]";
#pragma warning restore 414

    private IEnumerator ProcessTwitchCommand(string input)
    {
      string[] coordSplit = input.ToUpperInvariant().Split(' ');
      for (int i = 0; i < coordSplit.Length; i++)
      {
        if (coordSplit[i].Length != 2 || !"ABCDE".Contains(coordSplit[i][0]) || !"1234".Contains(coordSplit[i][1]))
          yield break;
      }
      if (!active)
        yield return "sendtochaterror You cannot select pinches while the module is deactivated!";
      yield return null;
      for (int i = 0; i < coordSplit.Length; i++)
      {
        buttons["1234".IndexOf(coordSplit[i][1]) * 5 + "ABCDE".IndexOf(coordSplit[i][0])].OnInteract();
        yield return new WaitForSeconds(.1f);
      }
    }
}
