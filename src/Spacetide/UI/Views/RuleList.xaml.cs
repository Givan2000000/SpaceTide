using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;
using Spacetide.Core;

namespace Spacetide.UI.Views
{
    /// <summary>Who may do what with a file or folder: the entries of its access list (FilePermissions.Entry).</summary>
    internal partial class RuleList : ListView
    {
        readonly GridColumns _columns;

        public RuleList()
        {
            InitializeComponent();
            _columns = new GridColumns(this, "permission-rules").Add(AccountColumn, "account", min: 90, texts: () => Texts(rule => rule.Account))
                .Add(AccessColumn, "access", min: 50, texts: () => Texts(rule => rule.Type))
                .Add(RightColumn, "right", min: 80, texts: () => Texts(rule => rule.Rights)).Add(SourceColumn, "source", min: 80, texts: () => Texts(rule => rule.Scope))
                .Fill(SourceColumn, RightColumn, AccountColumn);
        }

        protected override void OnItemsSourceChanged(IEnumerable before, IEnumerable now)
        {
            base.OnItemsSourceChanged(before, now);
            _columns?.ContentChanged();
        }

        IEnumerable<string> Texts(Func<FilePermissions.Entry, string> of) => Items.Cast<FilePermissions.Entry>().Take(150).Select(of);
    }
}
