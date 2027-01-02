using CommunityToolkit.Mvvm.ComponentModel;

namespace ClassIsland.Shared.Models.Profile;

/// <summary>
/// 代表一个科目分组。
/// </summary>
public class SubjectGroup : ObservableRecipient
{
    private string _name = "新科目分组";
    private string _color = "";

    /// <summary>
    /// 分组名称
    /// </summary>
    public string Name
    {
        get => _name;
        set
        {
            if (value == _name) return;
            _name = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 分组标题颜色，为空时跟随主题强调色。
    /// </summary>
    public string Color
    {
        get => _color;
        set
        {
            if (value == _color) return;
            _color = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 代表“未分组”。仅用于展示，不会存入档案。
    /// </summary>
    public static readonly SubjectGroup Ungrouped = new()
    {
        Name = "未分组"
    };
}
