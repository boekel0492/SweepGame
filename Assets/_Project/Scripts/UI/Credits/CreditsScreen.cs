using System.Collections.Generic;
using Sweep.Core;
using Sweep.UI.Core;
using UnityEngine.UIElements;

namespace Sweep.UI.Credits
{
    public sealed class CreditsScreen : UIScreen
    {
        public CreditsScreen(VisualElement root, CreditsData data) : base(root)
        {
            var grid = root.Require<VisualElement>("credits-grid");
            grid.Clear();
            List<CreditsData.Role> roles = data != null && data.Roles.Count > 0 ? data.Roles : CreditsData.Defaults();
            foreach (var role in roles)
            {
                var group = UIUtil.Div("cr__group");
                group.Add(UIUtil.Text(role.Title, "cr__role"));
                foreach (var name in role.Names) group.Add(UIUtil.Text(name, "cr__name"));
                grid.Add(group);
            }
            root.Require<Label>("credits-footer").text = $"{GameInfo.GameName} · {GameInfo.DevelopedBy} · All rights reserved.";
        }
    }
}
