using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

// Roadmap stage 4a: PlayerInteractor picks one interactable, using the range and view-angle rule
// Book and EscapeCar used before.
public class InteractionTests
{
    readonly List<GameObject> created = new List<GameObject>();

    T Make<T>(Vector3 position) where T : Interactable
    {
        var go = new GameObject(typeof(T).Name);
        go.transform.position = position;
        created.Add(go);
        return go.AddComponent<T>(); // defaults: 3 m range, 30 degree view angle
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var go in created) Object.DestroyImmediate(go);
        created.Clear();
    }

    static readonly Vector3 Body = Vector3.zero;
    static readonly Vector3 Cam = new Vector3(0f, 1.7f, 0f);
    static readonly Vector3 Forward = Vector3.forward;

    static Vector3 AtAngle(float degrees, float distance) =>
        Cam + Quaternion.Euler(0f, degrees, 0f) * Vector3.forward * distance;

    [Test]
    public void InRangeAndInView_IsSelected()
    {
        var book = Make<Book>(AtAngle(0f, 2f));
        Assert.AreSame(book, PlayerInteractor.SelectBest(new Interactable[] { book }, Body, Cam, Forward));
    }

    [Test]
    public void TooFar_IsNotSelected()
    {
        var book = Make<Book>(new Vector3(0f, 0f, 4f));
        Assert.IsNull(PlayerInteractor.SelectBest(new Interactable[] { book }, Body, Cam, Forward));
    }

    [Test]
    public void OutsideViewAngle_IsNotSelected()
    {
        var book = Make<Book>(AtAngle(45f, 2f));
        Assert.IsNull(PlayerInteractor.SelectBest(new Interactable[] { book }, Body, Cam, Forward));
    }

    [Test]
    public void SmallestViewAngleWins()
    {
        var a = Make<Book>(AtAngle(20f, 2f));
        var b = Make<Book>(AtAngle(-5f, 2f));
        Assert.AreSame(b, PlayerInteractor.SelectBest(new Interactable[] { a, b }, Body, Cam, Forward));
    }

    [Test]
    public void NotUsableNow_IsSkipped()
    {
        // The truck is usable only once the Stalker is activated; with no Stalker it is not.
        var truck = Make<EscapeCar>(AtAngle(0f, 2f));
        Assert.IsFalse(truck.CanInteract);
        Assert.IsNull(PlayerInteractor.SelectBest(new Interactable[] { truck }, Body, Cam, Forward));

        var book = Make<Book>(AtAngle(15f, 2f));
        Assert.AreSame(book, PlayerInteractor.SelectBest(new Interactable[] { truck, book }, Body, Cam, Forward));
    }

    [Test]
    public void FocusTogglesThePrompt()
    {
        var book = Make<Book>(AtAngle(0f, 2f));
        var prompt = new GameObject("Prompt");
        created.Add(prompt);
        book.promptUI = prompt;
        book.SetFocused(false);
        Assert.IsFalse(prompt.activeSelf);
        book.SetFocused(true);
        Assert.IsTrue(prompt.activeSelf);
    }
}
