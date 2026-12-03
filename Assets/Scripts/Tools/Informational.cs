using UnityEngine;

/* Marks a crop or animal as something the Spyglass can identify. */
public class Informational : MonoBehaviour
{
    [Tooltip("What the Spyglass should show when pointed at this")]
    public InfoData infoData;
}
