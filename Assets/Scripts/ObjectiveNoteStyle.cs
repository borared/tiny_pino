using TMPro;
using UnityEngine;

/// <summary>
/// Look of the objective note: font and paper picture.
/// The note loads the copy at Resources/UI/ObjectiveNoteStyle automatically.
/// </summary>
[CreateAssetMenu(fileName = "ObjectiveNoteStyle", menuName = "Tiny Pino/Objective Note Style")]
public class ObjectiveNoteStyle : ScriptableObject
{
    [Tooltip("TextMeshPro font asset for all text on the note. Empty = TextMeshPro's default font.")]
    public TMP_FontAsset font;

    [Tooltip("Multiplies every text size on the note. Handwriting fonts often need to be bigger.")]
    [Min(0.1f)] public float fontScale = 1.25f;

    [Tooltip("Paper picture behind the note. Empty = plain paper.")]
    public Texture paper;
}
