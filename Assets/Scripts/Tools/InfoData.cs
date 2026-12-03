using System.Collections.Generic;
using UnityEngine;

/* Educational info for a crop or animal (Create -> Education -> Info Data). */
[CreateAssetMenu(fileName = "NewInfo", menuName = "Education/Info Data")]
public class InfoData : ScriptableObject
{
    public enum Category { Crop, Animal, Tool }

    [Header("Identity")]
    public string displayName = "Unknown";
    public Category category = Category.Crop;

    [Header("Content")]
    [TextArea(2, 4)]
    [Tooltip("Shown first, as soon as the Spyglass is pointed at this -- one or two sentences")]
    public string summary;

    [Tooltip("Extra fun facts, paged through one at a time with the B button, in order. Keep each one short -- it reads like a dialogue line, not a paragraph.")]
    public List<string> facts = new List<string>();

    [Tooltip("Citations for the summary and facts above, so the content can be checked and cited. " +
             "Not shown in game; see Evergarden_Info_Text_and_Sources.txt.")]
    public List<string> sources = new List<string>();
}
