using Godot;

namespace GrimSpace.Components;

public sealed partial class InlineEditor : Control
{
	private readonly Control _display;
	private readonly Button _displayButton;
	private readonly VBoxContainer _fields;
	private readonly TextEdit[] _inputs;
	private readonly float _width;
	private readonly float _minimumHeight;
	private string[] _values;
	private bool _editing;

	public event Action<IReadOnlyList<string>>? Saved;

	public InlineEditor(
		Control display,
		TextEdit[] inputs,
		float width,
		float minimumHeight)
	{
		ArgumentNullException.ThrowIfNull(display);
		ArgumentNullException.ThrowIfNull(inputs);
		if (inputs.Length == 0 || inputs.Any(input => input is null))
			throw new ArgumentException("At least one text field is required.", nameof(inputs));

		_inputs = inputs.ToArray();
		_values = _inputs.Select(input => input.Text).ToArray();
		_width = width;
		_minimumHeight = minimumHeight;
		CustomMinimumSize = new Vector2(width, minimumHeight);
		SizeFlagsHorizontal = SizeFlags.ExpandFill;

		_display = display;
		_display.AnchorRight = 1f;
		_display.AnchorBottom = 1f;
		_display.MouseFilter = MouseFilterEnum.Ignore;
		AddChild(_display);

		_displayButton = new Button
		{
			Flat = true,
			TooltipText = "Edit",
			MouseDefaultCursorShape = CursorShape.PointingHand,
			AnchorRight = 1f,
			AnchorBottom = 1f,
		};
		AddChild(_displayButton);

		_fields = new VBoxContainer
		{
			Visible = false,
			AnchorRight = 1f,
			AnchorBottom = 1f,
		};
		_fields.AddThemeConstantOverride("separation", 2);
		foreach (var field in _inputs)
		{
			field.GuiInput += input => HandleInput(input, field);
			_fields.AddChild(field);
		}
		AddChild(_fields);

		_displayButton.Pressed += BeginEdit;
		_display.MinimumSizeChanged += UpdateHeight;
		_fields.MinimumSizeChanged += UpdateHeight;
		Ready += UpdateHeight;
	}

	public override void _Input(InputEvent @event)
	{
		if (_editing && IsVisibleInTree()
			&& @event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }
			&& !GetGlobalRect().HasPoint(GetGlobalMousePosition()))
			Cancel();
	}

	public void SetValues(params string[] values)
	{
		ArgumentNullException.ThrowIfNull(values);
		if (values.Length != _inputs.Length)
			throw new ArgumentException("Value count must match the editor fields.", nameof(values));
		_values = values.ToArray();
		Cancel();
	}

	public void Cancel()
	{
		_editing = false;
		for (var i = 0; i < _inputs.Length; i++)
		{
			_inputs[i].Text = _values[i];
			_inputs[i].ReleaseFocus();
		}
		_fields.Hide();
		_display.Show();
		_displayButton.Show();
		UpdateHeight();
	}

	private void BeginEdit()
	{
		_display.Hide();
		_displayButton.Hide();
		_fields.Show();
		_editing = true;
		UpdateHeight();
		_inputs[0].GrabFocus();
	}

	private void HandleInput(InputEvent input, TextEdit field)
	{
		if (!_editing || input is not InputEventKey { Pressed: true, Echo: false } key)
			return;
		if (key.Keycode is Key.Enter or Key.KpEnter)
		{
			field.AcceptEvent();
			var values = _inputs.Select(entry => entry.Text).ToArray();
			Cancel();
			Saved?.Invoke(values);
		}
		else if (key.Keycode == Key.Escape)
		{
			field.AcceptEvent();
			Cancel();
		}
	}

	private void UpdateHeight()
	{
		var content = _editing ? _fields : _display;
		var height = Mathf.Max(_minimumHeight, content.GetCombinedMinimumSize().Y);
		CustomMinimumSize = new Vector2(_width, height);
	}
}
