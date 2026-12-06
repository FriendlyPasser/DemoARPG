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
            string text =
                "<b>WASD</b> 移动，鼠标决定朝向\n" +
                "<b>左键</b> 移动 / 点击敌人攻击（可按住）\n" +
                "<b>Shift+左键</b> 原地攻击\n" +
                "<b>右键</b> 重击\n" +
                "<b>Q</b> 旋风斩" + Cd(player != null ? player.SpinCooldownLeft : 0f) + "\n" +
                "<b>空格</b> 翻滚" + Cd(player != null ? player.DodgeCooldownLeft : 0f) + "\n" +
                "<b>滚轮</b> 缩放";
            GUI.Label(new Rect(16, 12, 420, 240), text, style);
        }

        static string Cd(float left) { return left > 0.05f ? "  (" + left.ToString("0.0") + "s)" : ""; }
    }
}
