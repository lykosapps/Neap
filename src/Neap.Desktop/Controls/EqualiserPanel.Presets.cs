using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Neap.Core.Presets;
using Neap.Desktop.Localization;

namespace Neap.Desktop.Controls;

public partial class EqualiserPanel : UserControl
{
    // -- the slots ---------------------------------------------------------

    /// <summary>The list a preset's row belongs in: the headset's own above the rule, yours below.</summary>
    private StackPanel ListFor(Preset preset) => preset.Custom ? CustomSlots : FactorySlots;

    private void BuildSlots()
    {
        FactorySlots.Children.Clear();
        CustomSlots.Children.Clear();
        if (_state is null) return;

        foreach (var preset in _state.Presets)
            ListFor(preset).Children.Add(SlotChip(preset));

        int free = _state.FreeSlots.Count;
        NewButton.IsEnabled = free > 0;
        FreeSlots.Text = _state.FullyRead
            ? Strings.Format("Equaliser_FreeSlots", free, PresetStore.CustomSlots)
            : Strings.Get("Preset_SlotsUnread");
    }

    /// <summary>
    /// Builds a preset's row in the list: its button, with its name and a tag
    /// for an edit, and for a custom preset a delete button beside it.
    /// </summary>
    /// <remarks>
    /// The delete button sits beside the chip, not inside it; a button inside
    /// a button confuses keyboard and screen-reader navigation.
    /// </remarks>
    private Grid SlotChip(Preset preset)
    {
        var slot = new Grid
        {
            ColumnDefinitions = preset.Custom
                ? new ColumnDefinitions { new(1, GridUnitType.Star), new(DeleteWidth, GridUnitType.Pixel) }
                : new ColumnDefinitions("*"),
            ColumnSpacing = Space.XS,
        };

        var pill = new Border { Classes = { "edited" }, IsVisible = false };
        var edited = new TextBlock();
        Uid.SetValue(edited, "Equaliser_Edited");
        pill.Child = edited;
        Grid.SetColumn(pill, 2);

        var name = new TextBlock
        {
            Text = preset.Name,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis,
            TextWrapping = Avalonia.Media.TextWrapping.NoWrap,
        };
        Grid.SetColumn(name, 1);

        var face = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            ColumnSpacing = Space.S,
            Classes = { "face" },
            Children = { new Border { Classes = { "marker" } }, name, pill },
        };

        // The chip spans the whole row, so the name has all of it until the
        // delete button shows over its end; see Button.remove in Curves.axaml.
        var chip = new Button { Content = face, Classes = { "chip" } };
        if (preset.Custom) Grid.SetColumnSpan(chip, 2);
        ToolTip.SetTip(chip, preset.Name);
        AutomationProperties.SetName(chip, preset.Name);
        chip.Click += async (_, _) =>
        {
            _confirmingDelete = null;
            var before = _current;
            await AppServices.Presets.Select(Bank, preset);
            Paint();
            Record(before);
        };
        slot.Children.Add(chip);
        slot.Tag = new Row(preset, chip, pill);
        if (preset.Custom) slot.Classes.Add("slot");

        // Only a custom preset can be deleted, and any of them can, without
        // choosing it first: the headset deletes by name.
        if (preset.Custom)
        {
            var remove = new Button
            {
                Content = new PathIcon { Width = 12, Height = 12, Data = (Avalonia.Media.Geometry)Application.Current!.FindResource("IconClose")! },
                Classes = { "remove" },
            };
            Grid.SetColumn(remove, 1);
            remove.HorizontalAlignment = HorizontalAlignment.Right;
            remove.Width = DeleteWidth;
            AutomationProperties.SetName(remove, Strings.Format("Equaliser_DeleteNamed", preset.Name));
            remove.Click += (_, _) =>
            {
                _confirmingDelete = preset.Name;
                Paint();
            };
            slot.Children.Add(remove);
        }

        return slot;
    }

    /// <summary>
    /// Builds the in-place confirmation that replaces a preset's chip while
    /// its deletion is pending: Delete and Cancel, with no dialog.
    /// </summary>
    /// <remarks>
    /// Either answer rebuilds the row and takes away the button the keyboard
    /// was on, so it is put back: on the preset after Cancel, and on the
    /// preset now in its place after Delete.
    /// </remarks>
    private Control ConfirmChip(Preset preset)
    {
        var delete = new Button { Content = Strings.Get("Equaliser_Delete") };
        var cancel = new Button { Content = Strings.Get("Dialog_Cancel") };
        var confirm = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = Space.S,
            Margin = new Thickness(Space.S, Space.XS),
            Children = { delete, cancel },
        };
        // The keyboard lands on the safe choice, where the delete button it
        // came from was, not on the destructive one.
        cancel.AttachedToVisualTree += (_, _) => Dispatcher.UIThread.Post(() => cancel.Focus());
        // "Delete" and "Cancel" on their own do not say what of.
        AutomationProperties.SetName(delete, Strings.Format("Equaliser_DeleteNamed", preset.Name));
        AutomationProperties.SetName(cancel, Strings.Format("Equaliser_KeepNamed", preset.Name));
        delete.Click += async (_, _) =>
        {
            // Deleting reads the bank back, which takes seconds; one press is one delete.
            delete.IsEnabled = cancel.IsEnabled = false;
            _confirmingDelete = null;
            int at = CustomSlots.Children.IndexOf(confirm);
            string? trouble = await AppServices.Presets.Delete(Bank, preset.Name);
            if (trouble is not null) await Complain(Strings.Get("Equaliser_CouldNotDelete"), trouble);
            // The keyboard is not taken back from wherever the person went while the bank was read.
            bool movedOn = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is Visual focused
                and not TopLevel && !confirm.IsVisualAncestorOf(focused);
            ShowStored();
            if (!movedOn) FocusCustom(at);
        };
        cancel.Click += (_, _) =>
        {
            _confirmingDelete = null;
            int at = CustomSlots.Children.IndexOf(confirm);
            Paint();
            FocusCustom(at);
        };
        return confirm;
    }

    /// <summary>Puts the keyboard on the custom preset at a place in the list, or the last one, or on New when there are none.</summary>
    /// <remarks>Posted, as the rows just built are not laid out yet.</remarks>
    private void FocusCustom(int at) => Dispatcher.UIThread.Post(() =>
    {
        var rows = CustomSlots.Children.Select(child => child.Tag).OfType<Row>().ToList();
        Control target = rows.Count > 0 ? rows[Math.Clamp(at, 0, rows.Count - 1)].Chip : NewButton;
        target.Focus();
    }, DispatcherPriority.Loaded);

    // -- saving ------------------------------------------------------------

    /// <summary>
    /// Saves the current curve as a new preset.
    /// </summary>
    /// <remarks>
    /// Saving and overwriting are two buttons, not one. A single button whose
    /// label changes with the selection puts the destructive action in the
    /// safe one's place, and a single Save whose dialog makes a new preset
    /// only if the name is changed hides its second meaning.
    /// </remarks>
    private async Task SaveAsNew()
    {
        if (_state is null) return;

        // An unchanged preset is being copied: the name starts as its copy.
        bool duplicating = EqualiserActions.For(AppServices.Presets.IsEdited(Bank), _state.Baseline).Duplicate;
        string suggested = duplicating && _state.Baseline is { } original
            ? PresetStore.CopyName(original.Name, Strings.Get("Equaliser_CopyName"),
                Strings.Get("Equaliser_CopyNameNumbered"), _state.Presets.Select(p => p.Name), Bank)
            : "";
        string name = await AskForName(
            Strings.Get(duplicating ? "Equaliser_DuplicateTitle" : "Equaliser_SaveTitle"), suggested);
        if (name.Length == 0) return;

        string? trouble = await AppServices.Presets.Save(Bank, name, null);
        if (trouble is not null)
        {
            await Complain(Strings.Get("Equaliser_CouldNotSave"), trouble);
            return;
        }
        ShowStored();
    }

    /// <summary>
    /// Writes the current curve over the custom preset it came from.
    /// </summary>
    /// <remarks>
    /// Replacing is a delete followed by a write, and the old curve cannot be
    /// had back, so the button asks first; see the confirmation it opens.
    /// </remarks>
    private async Task Overwrite()
    {
        if (_state?.Baseline is not { Custom: true } baseline) return;

        string? trouble = await AppServices.Presets.Save(Bank, baseline.Name, baseline.Name);
        if (trouble is not null)
        {
            await Complain(Strings.Get("Equaliser_CouldNotSave"), trouble);
            return;
        }
        ShowStored();
    }

    /// <summary>
    /// Asks for the new preset's name. Returns the trimmed name, or an empty
    /// string if the dialog was cancelled.
    /// </summary>
    /// <remarks>
    /// Anything that would refuse the save is reported while typing rather
    /// than as an error afterwards; see <see cref="PresetStore.Check"/>. A
    /// name at the length limit gets a note of its own. A taken name points
    /// at the Overwrite button, since replacing that preset is the likeliest
    /// reason to type its name.
    /// </remarks>
    private async Task<string> AskForName(string title, string suggested)
    {
        var field = new TextBox
        {
            Text = suggested,
            PlaceholderText = Strings.Get("Equaliser_NamePlaceholder"),
            MaxLength = PresetStore.MaxNameLength,
        };
        AutomationProperties.SetName(field, Strings.Get("Equaliser_NamePlaceholder"));
        var note = NameNote.For(field);
        var limit = new TextBlock
        {
            Text = Strings.Format("Preset_TooLong", PresetStore.MaxNameLength),
            Classes = { "caption", "secondary" },
        };

        var dialog = new NeapDialog
        {
            Heading = title,
            Body = new StackPanel { Spacing = Space.S, Children = { field, note, limit } },
            PrimaryButtonText = Strings.Get("Dialog_Save"),
            CloseButtonText = Strings.Get("Dialog_Cancel"),
        };

        void Judge()
        {
            if (_state is not { } state) return;
            string typed = (field.Text ?? "").Trim();
            var problem = PresetStore.Check(typed, state.Presets, Bank, state.FullyRead);
            // A name too long says so in the note itself, so the limit's own line would repeat it.
            limit.IsVisible = typed.Length >= PresetStore.MaxNameLength && problem != PresetNameProblem.TooLong;
            note.Text = problem switch
            {
                PresetNameProblem.Empty => Strings.Get("Equaliser_GiveName"),
                PresetNameProblem.Factory => Strings.Format("Equaliser_FactoryName", typed),
                PresetNameProblem.Taken => Strings.Format("Equaliser_NameTaken",
                    state.Custom.First(p => Core.Presets.PresetName.Same(p.Name, typed)).Name),
                PresetNameProblem.TooLong => Strings.Format("Preset_TooLong", PresetStore.MaxNameLength),
                PresetNameProblem.Unread => Strings.Get("Preset_SlotsUnread"),
                PresetNameProblem.Full => Strings.Format("Equaliser_SlotsFull", PresetStore.CustomSlots),
                _ => Strings.Format("Equaliser_FreeSlots", state.FreeSlots.Count, PresetStore.CustomSlots),
            };
            dialog.IsPrimaryButtonEnabled = problem == PresetNameProblem.None;
        }

        field.TextChanged += (_, _) => Judge();
        Judge();
        dialog.Opened += (_, _) =>
        {
            field.Focus();
            field.SelectAll();
        };

        bool answered = await dialog.ShowAsync(this);
        return answered ? (field.Text ?? "").Trim() : "";
    }

    private async Task Complain(string title, string trouble) => await new NeapDialog
    {
        Heading = title,
        Body = new TextBlock { Text = trouble },
        CloseButtonText = Strings.Get("Dialog_OK"),
    }.ShowAsync(this);

    private void PaintSlotStates(bool edited)
    {
        if (_state is null) return;
        var baseline = _state.Baseline;
        int factory = 0, custom = 0;
        foreach (var preset in _state.Presets)
        {
            var list = ListFor(preset);
            int index = preset.Custom ? custom++ : factory++;
            if (index >= list.Children.Count) continue;
            bool selected = baseline is not null && baseline.Id == preset.Id;

            if (_confirmingDelete == preset.Name)
            {
                list.Children[index] = ConfirmChip(preset);
                continue;
            }
            if (list.Children[index] is not Grid { Tag: Row held } || held.Preset.Id != preset.Id)
                list.Children[index] = SlotChip(preset);

            var row = (Row)((Grid)list.Children[index]).Tag!;
            row.Chip.Classes.Set("chosen", selected);
            ((Grid)list.Children[index]).Classes.Set("chosen", selected);
            row.Pill.IsVisible = selected && edited;
            // The colour says it to the eye; this says it to a screen reader.
            AutomationProperties.SetItemStatus(row.Chip, selected ? Strings.Get("Equaliser_Selected") : "");
        }
    }
}
