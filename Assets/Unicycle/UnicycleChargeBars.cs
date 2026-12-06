using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Drives your existing Q / E / A / D charge bars from the UnicycleController.
/// Drag the coloured fill Image of each bar into the slots.
/// Works with Images set to Image Type = Filled (uses fillAmount);
/// otherwise it scales the fill's height instead.
/// Enable this and disable the walking frog's bar script during the unicycle leg (via ControllerSwapZone "On Swap").
/// </summary>
public class UnicycleChargeBars : MonoBehaviour
{
    public UnicycleController unicycle;
    public Image qFill, eFill, aFill, dFill;

    [Header("Optional lean warning")]
    [Tooltip("Optional image that fades to red as you get close to falling.")]
    public Image leanWarning;
    public Color safeColor = new Color(1f, 1f, 1f, 0f);
    public Color dangerColor = new Color(1f, 0.15f, 0.15f, 0.6f);

    void Update()
    {
        if (unicycle == null) return;

        Set(qFill, unicycle.QCharge);
        Set(eFill, unicycle.ECharge);
        Set(aFill, unicycle.ACharge);
        Set(dFill, unicycle.DCharge);

        if (leanWarning)
        {
            float danger = Mathf.InverseLerp(unicycle.fallAngle * 0.5f, unicycle.fallAngle, Mathf.Abs(unicycle.Lean));
            leanWarning.color = Color.Lerp(safeColor, dangerColor, danger);
        }
    }

    static void Set(Image img, float value)
    {
        if (img == null) return;
        if (img.type == Image.Type.Filled) img.fillAmount = value;
        else
        {
            var s = img.rectTransform.localScale;
            img.rectTransform.localScale = new Vector3(s.x, value, s.z);
        }
    }
}
