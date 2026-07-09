return {
	Name = "CharacterAvatarEditorButton",
	Author = "filipero",
	Version = "1.0.0.0",
	Source = 0,
	Cover = "cover.jpg",
	Title = "Character Avatar Editor Button",
	Description = "Adds an 'Edit Appearance' button to the character page, letting you re-open the avatar editor for an existing character.",
	FrontendPlugins = {
		[1] = "CharacterAvatarEditorButton.dll",
	},
	BackendPlugins = {
		[1] = "CharacterAvatarEditorButtonBackend.dll",
	},
	DefaultSettings = {
		[1] = {
			SettingType = "Toggle",
			Key = "Enabled",
			DisplayName = "Enable Mod",
			Description = "Enable or disable the appearance editor button",
			DefaultValue = true,
		},
	},
	FileId = 1,
	WorkshopCover = nil,
	Visibility = 0,
	UpdateLogList = { },
	ChangeConfig = false,
	HasArchive = false,
	NeedRestartWhenSettingChanged = false,
}
