using SD = System.Drawing;
using WF = System.Windows.Forms;

namespace NovaAFK
{
    /// <summary>Mørk menu til systembakke-ikonet (samme farver som appen).</summary>
    internal class DarkMenuRenderer : WF.ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkColors()) { RoundedEdges = false; }

        protected override void OnRenderItemText(WF.ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? SD.Color.FromArgb(236, 236, 241) : SD.Color.FromArgb(107, 109, 124);
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(WF.ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = SD.Color.FromArgb(154, 156, 171);
            base.OnRenderArrow(e);
        }
    }

    internal class DarkColors : WF.ProfessionalColorTable
    {
        private static readonly SD.Color Bg = SD.Color.FromArgb(22, 23, 30);
        private static readonly SD.Color Sel = SD.Color.FromArgb(44, 46, 58);
        private static readonly SD.Color Line = SD.Color.FromArgb(44, 46, 56);

        public override SD.Color ToolStripDropDownBackground => Bg;
        public override SD.Color MenuBorder => Line;
        public override SD.Color MenuItemBorder => Sel;
        public override SD.Color MenuItemSelected => Sel;
        public override SD.Color MenuItemSelectedGradientBegin => Sel;
        public override SD.Color MenuItemSelectedGradientEnd => Sel;
        public override SD.Color MenuItemPressedGradientBegin => Sel;
        public override SD.Color MenuItemPressedGradientEnd => Sel;
        public override SD.Color ImageMarginGradientBegin => Bg;
        public override SD.Color ImageMarginGradientMiddle => Bg;
        public override SD.Color ImageMarginGradientEnd => Bg;
        public override SD.Color SeparatorDark => Line;
        public override SD.Color SeparatorLight => Bg;
    }
}
