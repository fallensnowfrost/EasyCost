using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace EasyCost.Desktop;

internal sealed class MoneyBox : TextBox
{
    private string accepted = "";

    public MoneyBox()
    {
        SetResourceReference(StyleProperty, typeof(TextBox));
        InputMethod.SetIsInputMethodEnabled(this, false);
        InputScope = new InputScope { Names = { new InputScopeName(InputScopeNameValue.Number) } };
        AllowDrop = false;
        GotKeyboardFocus += (_,_) => { if (!IsReadOnly) SelectAll(); };
        PreviewMouseLeftButtonDown += (_,e) =>
        {
            if (!IsKeyboardFocusWithin && !IsReadOnly) e.Handled = Focus();
        };
        ToolTip = "只接受数字和一个小数点，最多两位小数";
        DataObject.AddPastingHandler(this, (_, e) =>
        {
            if (e.DataObject.GetData(DataFormats.UnicodeText) is not string text || !CanInsert(text))
                e.CancelCommand();
            else e.FormatToApply = DataFormats.UnicodeText;
        });
    }

    // A trailing point is valid while typing. Ledger.ParseFen checks the finished value.
    internal static bool ValidDraft(string value) => value.Length == 0 ||
        (value.Length <= 20 && Regex.IsMatch(value, @"\A[0-9]{1,17}(?:\.[0-9]{0,2})?\z") &&
         decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) &&
         n <= long.MaxValue / 100m);

    internal bool CanInsert(string text) => !IsReadOnly && text.Length <= 20 &&
        ValidDraft(Text.Remove(SelectionStart, SelectionLength).Insert(SelectionStart, text));

    protected override void OnPreviewTextInput(TextCompositionEventArgs e)
    {
        if (!CanInsert(e.Text)) e.Handled = true;
        else base.OnPreviewTextInput(e);
    }

    protected override void OnTextChanged(TextChangedEventArgs e)
    {
        // Cover deletion of a leading digit, automation and alternate edit commands.
        if (!ValidDraft(Text))
        {
            int caret = SelectionStart;
            Text = accepted;
            CaretIndex = Math.Min(caret, accepted.Length);
            return;
        }
        accepted = Text;
        base.OnTextChanged(e);
    }
}
