return {
	Name = "CharacterAvatarEditorButton",
	Author = "filipero",
	Version = "1.0.0.0",
	Source = 0,
	Cover = "cover.jpg",
	Title = "Character Avatar Editor",
	Description = "Adds an \'Edit Appearance\' button to the character page, letting you re-open the avatar editor for an existing character. Source code: https://github.com/filipero/taiwu-character-avatar-editor",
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
	FileId = 3760912285,
	Visibility = 0,
	UpdateLogList = {
		[1] = {
			Timestamp = 1783575225,
		},
		[2] = {
			Timestamp = 1783575296,
		},
	},
	ChangeConfig = false,
	HasArchive = false,
	NeedRestartWhenSettingChanged = false,
	GameVersion = "1.0.55",
	WorkshopCover = "cover.jpg",
	TagList = {
		[1] = "Modifications",
		[2] = "Arts",
	},
	SettingGroups = {
		[1] = "Default",
	},
}
