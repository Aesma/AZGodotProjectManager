public class GameplayEditor : ModuleRules
{
    public override ModuleType Type => ModuleType.Editor;

    public override void Configure()
    {
        PrivateDependencies.Add("Gameplay");
        PrivateDependencies.Add("DemoLabel");
        EditorPlugins.Add("DemoEditorPlugin");
        RuntimeDependencies.Add("DemoEditorOnly.txt");
    }
}
