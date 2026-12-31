using System; using System.Drawing; using System.Drawing.Drawing2D; using System.Windows.Forms; namespace DotAbyssLite {
internal sealed class Skyline : Panel
	{
		public Skyline()
		{
			DoubleBuffered = true;
		}

		protected override void OnPaintBackground(PaintEventArgs e)
		{
			if (base.Width < 1 || base.Height < 1)
			{
				return;
			}
			Graphics graphics = e.Graphics;
			using (LinearGradientBrush brush = new LinearGradientBrush(base.ClientRectangle, Color.FromArgb(25, 43, 67), Color.FromArgb(36, 75, 87), 0f))
			{
				graphics.FillRectangle(brush, base.ClientRectangle);
			}
			float num = (float)base.Height / 112f;
			using (SolidBrush brush2 = new SolidBrush(Color.FromArgb(145, 191, 200)))
			{
				for (int i = 0; i < 23; i++)
				{
					graphics.FillRectangle(brush2, (float)base.Width - (float)(24 + i * 47 % 300) * num, (float)(10 + i * 23 % 68) * num, 2f * num, 2f * num);
				}
			}
			using (SolidBrush brush3 = new SolidBrush(Color.FromArgb(251, 191, 104)))
			{
				for (int j = -8; j <= 8; j++)
				{
					int num2 = (int)Math.Round(Math.Sqrt(70 - j * j));
					graphics.FillRectangle(brush3, (float)base.Width - (float)(99 + 2 * num2) * num, (float)(39 + j * 2) * num, (float)(4 * num2) * num, 2f * num + 1f);
				}
			}
			for (int k = 0; k < 3; k++)
			{
				using (SolidBrush brush4 = new SolidBrush((new Color[3]
				{
					Color.FromArgb(38, 92, 106),
					Color.FromArgb(24, 64, 83),
					Color.FromArgb(16, 38, 58)
				})[k]))
				{
					for (int l = 0; l < 43; l++)
					{
						int val = 3 + (int)(Math.Abs(Math.Sin((double)l * 0.137 + (double)(k * 2))) * (double)(14 - k * 3));
						val = Math.Min(val, 43 - l);
						graphics.FillRectangle(brush4, (float)base.Width - (float)((l + 1) * 8) * num, (float)base.Height - (float)(val * 4) * num, 8f * num + 1f, (float)(val * 4) * num);
					}
				}
			}
			using (SolidBrush brush5 = new SolidBrush(Color.FromArgb(125, 235, 203)))
			{
				string[] array = new string[7] { "1111100", "1100110", "0000011", "1110011", "0000011", "1100110", "1111100" };
				for (int m = 0; m < 7; m++)
				{
					for (int n = 0; n < 7; n++)
					{
						if (array[m][n] == '1')
						{
							graphics.FillRectangle(brush5, (float)(22 + n * 6) * num, (float)(34 + m * 6) * num, 6f * num + 0.5f, 6f * num + 0.5f);
						}
					}
				}
			}
			using (Font font = new Font("Segoe UI", 20f, FontStyle.Bold))
			{
				using (Font font2 = new Font("Microsoft YaHei UI", 9f))
				{
					graphics.DrawString("DotAbyss   /   Lite", font, Brushes.White, 82f * num, 21f * num);
					using (SolidBrush brush6 = new SolidBrush(Color.FromArgb(186, 212, 224)))
					{
						graphics.DrawString("剧情模式    /    抽卡模拟    /    战斗演练", font2, brush6, 85f * num, 66f * num);
					}
				}
			}
		}
	}
}