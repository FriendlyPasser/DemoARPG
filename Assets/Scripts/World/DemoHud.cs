using UnityEngine;

namespace DemoARPG
{
    public class DemoHud : MonoBehaviour
    {
        public PlayerController player;
        GUIStyle style;

        void OnGUI()
        {
            if (style == null) style = new GUIStyle(GUI.skin.label) { fontSize = 16, richText = true };
            GUI.color = Color.white;
            var sb = new System.Text.StringBuilder("<b>WASD</b> 移动，鼠标决定朝向\n");
            if (player != null)
            {
                foreach (var slot in player.slots)
                    if (slot.skill != null) sb.Append("<b>").Append(slot.keyLabel).Append("</b> ").Append(slot.skill.displayName).Append(Cd(slot.CooldownLeft)).Append('\n');
                sb.Append("<b>空格</b> 翻滚").Append(Cd(player.DodgeCooldownLeft)).Append('\n');
            }
            sb.Append("<b>滚轮</b> 缩放");
            GUI.Label(new Rect(16, 12, 420, 320), sb.ToString(), style);
        }

        static string Cd(float left) { return left > 0.05f ? "  (" + left.ToString("0.0") + "s)" : ""; }
    }
}
