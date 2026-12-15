using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Sweep.Core;
using Sweep.Networking;
using Sweep.UI.Components;
using Sweep.UI.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sweep.UI.ServerBrowser
{
    /// <summary>Server list with search, sorting, refresh and a detail panel. Data comes from IServerListProvider.</summary>
    public sealed class ServerBrowserScreen : UIScreen
    {
        enum SortKey { Name, Map, Players, Ping }

        readonly IServerListProvider _provider;
        readonly Action<ServerInfo> _connect;
        readonly TextField _search;
        readonly ScrollView _list;
        readonly Label _count;
        readonly VisualElement _refreshIcon;
        readonly Button _connectButton;
        readonly Dictionary<SortKey, Button> _sortButtons = new Dictionary<SortKey, Button>();
        readonly Label _detailName, _detailMap, _detailPing, _detailPlayers, _detailRegion, _detailPreview;

        List<ServerInfo> _servers = new List<ServerInfo>();
        ServerInfo _selected;
        SortKey _sort = SortKey.Players;
        bool _ascending;
        bool _loading;
        float _spin;
        CancellationTokenSource _cts;

        public ServerBrowserScreen(VisualElement root, IServerListProvider provider, Action<ServerInfo> connect, Action back) : base(root)
        {
            _provider = provider;
            _connect = connect;
            root.Require<Button>("servers-back").clicked += back;
            root.Require<Label>("servers-version").text = GameInfo.VersionLabel;

            _search = root.Require<TextField>("server-search");
            _search.textEdition.placeholder = "Search by server or map…";
            _search.RegisterValueChangedCallback(_ => Rebuild(true));

            _list = root.Require<ScrollView>("server-list");
            _count = root.Require<Label>("server-count");
            _refreshIcon = root.Require<VisualElement>("refresh-icon");
            root.Require<Button>("server-refresh").clicked += Refresh;
            _connectButton = root.Require<Button>("server-connect");
            _connectButton.clicked += () => { if (_selected != null) _connect(_selected); };

            _detailName = root.Require<Label>("detail-name");
            _detailMap = root.Require<Label>("detail-map");
            _detailPing = root.Require<Label>("detail-ping");
            _detailPlayers = root.Require<Label>("detail-players");
            _detailRegion = root.Require<Label>("detail-region");
            _detailPreview = root.Require<Label>("detail-preview");

            AddSort(root, "sort-name", SortKey.Name, "SERVER");
            AddSort(root, "sort-map", SortKey.Map, "MAP");
            AddSort(root, "sort-players", SortKey.Players, "PLAYERS");
            AddSort(root, "sort-ping", SortKey.Ping, "PING");

            _refreshIcon.schedule.Execute(SpinTick).Every(16);
            UpdateDetail();
        }

        void AddSort(VisualElement root, string name, SortKey key, string label)
        {
            var b = root.Require<Button>(name);
            b.userData = label;
            b.clicked += () =>
            {
                if (_sort == key) _ascending = !_ascending;
                else { _sort = key; _ascending = key == SortKey.Name || key == SortKey.Map || key == SortKey.Ping; }
                Rebuild(true);
            };
            _sortButtons[key] = b;
        }

        protected override void OnShow()
        {
            if (_servers.Count == 0) Refresh();
            else Rebuild(true);
        }

        protected override void OnHide()
        {
            _cts?.Cancel();
        }

        async void Refresh()
        {
            if (_loading) return;
            _loading = true;
            _count.text = "REFRESHING…";
            _cts?.Cancel();
            _cts = new CancellationTokenSource();
            try
            {
                var result = await _provider.FetchServersAsync(_cts.Token);
                _servers = result.ToList();
                if (_selected != null) _selected = _servers.FirstOrDefault(s => s.Id == _selected.Id);
                if (_selected == null) _selected = _servers.FirstOrDefault();
                Rebuild(true);
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                Debug.LogException(e);
                Toast.Show(Root, "Could not load servers", Toast.Kind.Error);
            }
            finally
            {
                _loading = false;
                UpdateCount();
            }
        }

        void SpinTick(TimerState t)
        {
            if (!_loading && Mathf.Approximately(_spin % 360f, 0f)) return;
            _spin += t.deltaTime * 0.6f;
            if (!_loading && _spin % 360f < 12f) _spin = 0f; // finish the turn, then stop upright
            _refreshIcon.style.rotate = new Rotate(new Angle(_spin % 360f, AngleUnit.Degree));
        }

        IEnumerable<ServerInfo> Filtered()
        {
            var q = (_search.value ?? "").Trim().ToLowerInvariant();
            var items = _servers.Where(s => q.Length == 0 || s.Name.ToLowerInvariant().Contains(q) || s.Map.ToLowerInvariant().Contains(q));
            items = _sort switch
            {
                SortKey.Name => _ascending ? items.OrderBy(s => s.Name) : items.OrderByDescending(s => s.Name),
                SortKey.Map => _ascending ? items.OrderBy(s => s.Map) : items.OrderByDescending(s => s.Map),
                SortKey.Ping => _ascending ? items.OrderBy(s => s.PingMs) : items.OrderByDescending(s => s.PingMs),
                _ => _ascending ? items.OrderBy(s => s.Players) : items.OrderByDescending(s => s.Players),
            };
            return items;
        }

        void Rebuild(bool animate)
        {
            foreach (var pair in _sortButtons)
            {
                bool active = pair.Key == _sort;
                pair.Value.EnableInClassList("sb__col-head--active", active);
                pair.Value.text = (string)pair.Value.userData + (active ? (_ascending ? "  ▲" : "  ▼") : "");
            }

            _list.Clear();
            int i = 0;
            foreach (var s in Filtered())
            {
                var row = BuildRow(s);
                _list.Add(row);
                if (animate) UIUtil.AnimateIn(row, "sb__row--enter", 16 + i * 22);
                i++;
            }
            if (i == 0) _list.Add(UIUtil.Text(_servers.Count == 0 ? "No servers." : "No servers match your search.", "sb__empty"));
            UpdateCount(i);
            UpdateDetail();
        }

        void UpdateCount(int? shown = null)
        {
            if (_loading) return;
            int n = shown ?? Filtered().Count();
            _count.text = n + (n == 1 ? " SERVER" : " SERVERS");
        }

        VisualElement BuildRow(ServerInfo s)
        {
            var row = new Button { text = "" };
            row.AddToClassList("sb__row");
            row.EnableInClassList("sb__row--selected", _selected == s);
            row.clicked += () => Select(s);
            row.RegisterCallback<ClickEvent>(e => { if (e.clickCount == 2) _connect(s); });

            var nameCell = UIUtil.Div("row sb__col-name");
            nameCell.style.overflow = Overflow.Hidden;
            var name = UIUtil.Text(s.Name, "sb__name");
            name.style.flexShrink = 1;
            nameCell.Add(name);
            if (s.Official) nameCell.Add(UIUtil.Text("OFFICIAL", "sb__badge"));
            row.Add(nameCell);

            var map = UIUtil.Text(s.Map, "sb__cell sb__col-map");
            row.Add(map);

            var players = UIUtil.Div("row sb__col-players");
            players.Add(UIUtil.Text($"{s.Players}/{s.MaxPlayers}", "sb__players-text"));
            var bar = UIUtil.Div("sb__players-bar");
            var fill = UIUtil.Div("sb__players-fill");
            fill.style.width = Length.Percent(Mathf.Clamp01((float)s.Players / Mathf.Max(1, s.MaxPlayers)) * 100f);
            if ((float)s.Players / Mathf.Max(1, s.MaxPlayers) >= 0.9f) fill.AddToClassList("sb__players-fill--full");
            bar.Add(fill);
            players.Add(bar);
            row.Add(players);

            var ping = UIUtil.Text(s.PingMs + " ms", "sb__ping " + PingClass(s.PingMs));
            row.Add(ping);
            return row;
        }

        static string PingClass(int ms) => ms < 60 ? "ping--good" : ms < 120 ? "ping--mid" : "ping--bad";

        void Select(ServerInfo s)
        {
            _selected = s;
            foreach (var child in _list.Children())
                child.EnableInClassList("sb__row--selected", false);
            int index = Filtered().ToList().IndexOf(s);
            if (index >= 0 && index < _list.childCount) _list[index].EnableInClassList("sb__row--selected", true);
            UpdateDetail();
        }

        void UpdateDetail()
        {
            bool has = _selected != null;
            _connectButton.SetEnabled(has && !_selected.IsFull);
            _connectButton.text = has && _selected.IsFull ? "SERVER FULL" : "CONNECT";
            _detailName.text = has ? _selected.Name : "No server selected";
            _detailMap.text = has ? _selected.Map : "—";
            _detailPing.text = has ? _selected.PingMs + " ms" : "—";
            _detailPlayers.text = has ? $"{_selected.Players} / {_selected.MaxPlayers}" : "—";
            _detailRegion.text = has ? _selected.Region : "—";
            _detailPreview.text = has ? $"[MAP PREVIEW · {_selected.Map.ToUpperInvariant()}]" : "[MAP PREVIEW]";
        }
    }
}
