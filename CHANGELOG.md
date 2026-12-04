# Changelog

## [0.5.1](https://github.com/spotify/confidence-sdk-dotnet/compare/v0.5.0...v0.5.1) (2026-12-04)


### 🐛 Bug Fixes

* run PR title lint on pull_request event ([b56fac8](https://github.com/spotify/confidence-sdk-dotnet/commit/b56fac82116364941e291e8f189ee97a716da50a))

## [0.5.0](https://github.com/spotify/confidence-sdk-dotnet/compare/v0.4.0...v0.5.0) (2026-10-08)


### ✨ New Features

* add experimental .NET Framework support via .NET Standard 2.0 ([#54](https://github.com/spotify/confidence-sdk-dotnet/issues/54)) ([e9ce187](https://github.com/spotify/confidence-sdk-dotnet/commit/e9ce187b93a98074f90abcf41d97c85e99a57531))

## [0.4.0](https://github.com/spotify/confidence-sdk-dotnet/compare/v0.3.2...v0.4.0) (2026-09-08)


### ✨ New Features

* **unity:** add event tracking ([#51](https://github.com/spotify/confidence-sdk-dotnet/issues/51)) ([6710842](https://github.com/spotify/confidence-sdk-dotnet/commit/671084234dd1f3309a825efc13e6b8b14d29f0f6))
* **unity:** add telemetry to Unity SDK ([#39](https://github.com/spotify/confidence-sdk-dotnet/issues/39)) ([0aca7c3](https://github.com/spotify/confidence-sdk-dotnet/commit/0aca7c3749fb19f507cce48aab5cc290f3dd8ed1))

## [0.3.2](https://github.com/spotify/confidence-sdk-dotnet/compare/v0.3.1...v0.3.2) (2026-08-27)


### 🐛 Bug Fixes

* support custom resolver URLs ([#48](https://github.com/spotify/confidence-sdk-dotnet/issues/48)) ([b2533a1](https://github.com/spotify/confidence-sdk-dotnet/commit/b2533a1bbedcc332bc70b0dc83b9bdead0e9a736))

## [0.3.1](https://github.com/spotify/confidence-sdk-dotnet/compare/v0.3.0...v0.3.1) (2026-08-14)


### 🐛 Bug Fixes

* **ci:** pin GitHub Actions to commit SHAs ([a3bf7d9](https://github.com/spotify/confidence-sdk-dotnet/commit/a3bf7d9e348b9b91686eac446ef4e29436805807))
* propagate SDK error details through OpenFeature provider ([#45](https://github.com/spotify/confidence-sdk-dotnet/issues/45)) ([93b1aac](https://github.com/spotify/confidence-sdk-dotnet/commit/93b1aac07cd28116af63644d9f47804f9be39a05))

## [0.3.0](https://github.com/spotify/confidence-sdk-dotnet/compare/v0.2.2...v0.3.0) (2026-04-02)


### ✨ New Features

* add telemetry to .NET SDK ([#38](https://github.com/spotify/confidence-sdk-dotnet/issues/38)) ([1405db6](https://github.com/spotify/confidence-sdk-dotnet/commit/1405db6c1f1732e2bbc5e5670d0984d1d89704f5))

## [0.2.2](https://github.com/spotify/confidence-sdk-dotnet/compare/v0.2.1...v0.2.2) (2026-03-30)


### 🐛 Bug Fixes

* **unity:** add Preserve attribute to all Newtonsoft DTO classes ([86e8766](https://github.com/spotify/confidence-sdk-dotnet/commit/86e87667051b21fa8961b44419b8922bf52a46b0))
* **unity:** prevent IL2CPP from stripping CustomDateTimeConverter ([#34](https://github.com/spotify/confidence-sdk-dotnet/issues/34)) ([6e006a8](https://github.com/spotify/confidence-sdk-dotnet/commit/6e006a8cad91f15d370061b839d7f4acba960718))

## [0.2.1](https://github.com/spotify/confidence-sdk-dotnet/compare/v0.2.0...v0.2.1) (2026-03-09)


### 🐛 Bug Fixes

* handle double-formatted integers in ConvertToType ([#31](https://github.com/spotify/confidence-sdk-dotnet/issues/31)) ([11585e4](https://github.com/spotify/confidence-sdk-dotnet/commit/11585e47554983a807715b442aba5cf90a089381))

## [0.2.0](https://github.com/spotify/confidence-sdk-dotnet/compare/v0.1.0...v0.2.0) (2026-02-23)


### 🐛 Bug Fixes

* Correct meta file for Unity SDK ([#25](https://github.com/spotify/confidence-sdk-dotnet/issues/25)) ([7dc8728](https://github.com/spotify/confidence-sdk-dotnet/commit/7dc8728d20b43d3e28ad963475d84708b24fd312))
* resolve flag properties when schema contains a "value" property ([#30](https://github.com/spotify/confidence-sdk-dotnet/issues/30)) ([45bdccf](https://github.com/spotify/confidence-sdk-dotnet/commit/45bdccfb245c61d559e15c049dec9b997dc10dbb))


### ✨ New Features

* Add unity sdk for openfeature and the confidence provider with an unity sample game ([#22](https://github.com/spotify/confidence-sdk-dotnet/issues/22)) ([36500a1](https://github.com/spotify/confidence-sdk-dotnet/commit/36500a150ed73ff2dfc891b8f392d3603b1e6dad))
* align Unity SDK with OpenFeature static-context paradigm ([#28](https://github.com/spotify/confidence-sdk-dotnet/issues/28)) ([74a2fb2](https://github.com/spotify/confidence-sdk-dotnet/commit/74a2fb26b2a41f0945c7c534915213c0e5b7da82))
* IFeatureProvider exposes an OnReady event ([#26](https://github.com/spotify/confidence-sdk-dotnet/issues/26)) ([4ee1f94](https://github.com/spotify/confidence-sdk-dotnet/commit/4ee1f94d944c6ff91a302b52a5efb3128d2403cb))
* use the unity-sdk from the github ([#24](https://github.com/spotify/confidence-sdk-dotnet/issues/24)) ([244173b](https://github.com/spotify/confidence-sdk-dotnet/commit/244173b86b26e315c7e2fbf8abc3077148d689d8))

## [0.1.0](https://github.com/spotify/confidence-sdk-dotnet/compare/v0.0.1...v0.1.0) (2025-08-14)


### 🐛 Bug Fixes

* add additional files for release please ([cd5dc01](https://github.com/spotify/confidence-sdk-dotnet/commit/cd5dc010dff540403a8c610071737fe44dd33e95))
* add JsonElement support to OpenFeature provider ([#6](https://github.com/spotify/confidence-sdk-dotnet/issues/6)) ([54d13f4](https://github.com/spotify/confidence-sdk-dotnet/commit/54d13f40167fe87dad8a9b23f3cb6c55ae4e0a0d))
* async await fix ([#5](https://github.com/spotify/confidence-sdk-dotnet/issues/5)) ([6f920b0](https://github.com/spotify/confidence-sdk-dotnet/commit/6f920b053fc16bc0e755adfa35d800d2a5720896))
* remove unecessary async-await patterns ([6f920b0](https://github.com/spotify/confidence-sdk-dotnet/commit/6f920b053fc16bc0e755adfa35d800d2a5720896))
* trigger release please on main branch ([e1d7779](https://github.com/spotify/confidence-sdk-dotnet/commit/e1d777976879bf4e5efabec100c92a1a42c9593c))
* update release please output ([26b37ed](https://github.com/spotify/confidence-sdk-dotnet/commit/26b37ed448aae0e6a7a35c3db5acd0eae7bae3fc))


### ✨ New Features

* add getValue API's ([#8](https://github.com/spotify/confidence-sdk-dotnet/issues/8)) ([90c1342](https://github.com/spotify/confidence-sdk-dotnet/commit/90c1342667b0af431125bf1637596bdfb879518e))
* add support for dot notation ([#7](https://github.com/spotify/confidence-sdk-dotnet/issues/7)) ([0383c52](https://github.com/spotify/confidence-sdk-dotnet/commit/0383c52b8678037081f26f82682e9c68c1d56d61))
