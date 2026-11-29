#if UNITY_EDITOR
using UnityEditor;

[CustomEditor(typeof(TitleDataBlock))]
public sealed class TitleDataBlockEditor : TextDataBlockEditor<TitleTextData>
{
    protected override TitleTextData Data
    {
        get => ((TitleDataBlock)target).Data;
        set => ((TitleDataBlock)target).Data = value;
    }

    protected override string RebuildLabel => "称号データテキスト再構築";
    protected override string SetMessage => "称号・能力値・効果をセットしました。入力テキストは変更していません。";
    protected override string Normalize(string text) => TitleTextConverter.Normalize(text);
    protected override TitleTextData Parse(string text) => TitleTextConverter.Parse(text);
    protected override string Build(TitleTextData data) => TitleTextConverter.Build(data);
}
#endif
