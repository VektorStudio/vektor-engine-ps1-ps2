/*
 * P08 (21/11/2026): os protótipos dos autotestes que o laço do jogo chama. Os autotestes ficam em main_autotestes.c,
 * que o main.c inclui no fim (o mesmo arquivo compilado: as variáveis e as funções static do main.c continuam static e
 * o código gerado não muda). Só o main.c inclui este arquivo, depois dos tipos e dos includes dele.
 */
#ifndef MAIN_AUTOTESTES_H
#define MAIN_AUTOTESTES_H

static void Ps1_CdSelfTest(void);
static void Ps1_CdIndexSelfTest(void);
static void Ps1_SpuSelfTest(void);
static void Ps1_ReverbSelfTest(void);
static void Ps1_SfxSelfTest(void);
static void Ps1_SoundRoofSelfTest(void);
static void Ps1_SoundSelfTest(void);
static void Ps1_SpuRouboSelfTest(void);
static void Ps1_PitchVariationSelfTest(void);
static void Ps1_DoorSoundSelfTest(void);
static void Ps1_PtiSelfTest(void);
static void Ps1_SpuGroupSelfTest(void);
static void Ps1_OcclusionSelfTest(void);
static void Ps1_DopplerSelfTest(void);
static void Ps1_PlacedSoundSelfTest(void);
static void Ps1_LipSyncSelfTest(void);
static void Ps1_PitchModSelfTest(void);
static void Ps1_CddaSelfTest(void);
static void Ps1_MusicSelfTest(void);
static void Ps1_ScareSelfTest(void);
static void Ps1_AffineSelfTest(void);
static void Ps1_TJunctionSelfTest(void);
static void Ps1_RasterSelfTest(void);
static void __attribute__((noinline)) Ps1_UnalignedSelfTest(void);
static void Ps1_FogLayerSelfTest(void);
static void Ps1_WeaponSelfTest(void);
static void Ps1_CombatSelfTest(void);
static void Ps1_AiSelfTest(void);
static void Ps1_CharacterSelfTest(void);
static void Ps1_PaletteSelfTest(void);
static void Ps1_EnemyPaletteSelfTest(void);
static void Ps1_FaceSelfTest(void);
static void Ps1_SkinSelfTest(void);
static void Ps1_SkinPatchSelfTest(void);
static void Ps1_RoomSelfTest(void);
static void Ps1_LightSelfTest(void);
static void Ps1_PointLightSelfTestComLuzViva(void);
static void Ps1_PerfSelfTest(void);
static void Ps1_GpuSelfTest(void);
static void Ps1_CharLoadSelfTest(void);
static void Ps1_FlashSelfTest(void);
static void Ps1_FlashFaixaSelfTest(void);
static void Ps1_FogRoomSelfTest(void);
static void Ps1_StreamSelfTest(void);
static void Ps1_ExprSelfTest(void);
static void Ps1_Seamless2SelfTest(void);
static void Ps1_Seamless3SelfTest(void);
static void Ps1_SeamlessSelfTest(void);
static void Ps1_EnemyIkSelfTest(void);
static void Ps1_ZoneClipSelfTest(void);
static void Ps1_FireSelfTest(void);
static void Ps1_ScriptObjSelfTest(void);
static void Ps1_MaskSelfTest(void);
static void Ps1_RootSelfTest(void);
static void Ps1_BlendSelfTest(void);
static void Ps1_FootIkSelfTest(void);
static void Ps1_IkGrandeSelfTest(void);
static void Ps1_MathFixSelfTest(void);
static void Ps1_FollowCamSelfTest(void);
static void Ps1_ShakeSelfTest(void);
static void Ps1_StepSelfTest(void);
static void Ps1_ItemSelfTest(void);
static void Ps1_EscolhaSelfTest(void); /* EF59 */
static void Ps1_ParamSelfTest(void); /* CP1 */
static void Ps1_FilmSelfTest(void);
static void Ps1_TrocaSelfTest(void); /* F26 */
static void Ps1_DuckSelfTest(void);
static void Ps1_AreaSelfTest(void);
static void Ps1_CutCurvaSelfTest(void);
static void Ps1_CutsceneSelfTest(void);
static void Ps1_CollisionSelfTest(void);
static void Ps1_WalkSelfTest(void);
static void Ps1_JumpSelfTest(void);
static void Ps1_NavFloorSelfTest(const RoomDefinition *real);
static void Ps1_NavPilarSelfTest(const RoomDefinition *real);
static void Ps1_Nav3SelfTest(const RoomDefinition *real);
static void Ps1_CullSelfTest(void);
static void Ps1_PortalSelfTest(void);
static void Ps1_PortaPassaSelfTest(void);
static void Ps1_AtmosphereSelfTest(void);

#ifdef PS1_SELFTEST_GAMEPLAY
static void Ps1_CdRetrySelfTest(void);
static void Ps1_CdStreamSelfTest(void);
static void Ps1_PadSoltoSelfTest(void);
static void Ps1_InputSelfTest(void);
static void Ps1_PoisonSelfTest(void);
static void Ps1_HudSelfTest(void);
static void Ps1_FogLayersSelfTest(void);
static void Ps1_TremerSelfTest(void);
static void Ps1_ArenaSelfTest(void);
static void Ps1_AoSelfTest(void);
static void Ps1_VariantSelfTest(void);
static void Ps1_LuzSelfTest(void);
static void Ps1_RoboSelfTest(void);
static void Ps1_JumpAnimSelfTest(void);
static void Ps1_CharDrawSelfTest(void);
static void Ps1_MembroCheck(void); /* F60 */
static void Ps1_FantasmaCheck(void); /* F62 */
static void Ps1_DrawSelfTests(uint32_t frame);
static void Ps1_MenuSelfTest(fix16_t *pos_x, fix16_t *pos_y, fix16_t *pos_z);
static void Ps1_StartRoomSelfTest(void);
static void Ps1_RemapSelfTest(void);
static void Ps1_ResetSelfTest(void);
static void Ps1_GrainSelfTest(void);
static void Ps1_VibraSelfTest(void);
static void Ps1_CamCutSelfTest(void);
static void Ps1_CutTextSelfTest(void);
static void Ps1_TempoSelfTest(uint32_t frame); /* EF57: o tempo de jogo do save */
static void Ps1_ImpactSelfTest(void);
static void Ps1_CadernoSelfTest(void);
static void Ps1_HideSelfTest(void);
static void Ps1_AimSelfTest(void);
static void Ps1_AiSenseSelfTest(void);
static void Ps1_NpcSolidSelfTest(void);
static void Ps1_NpcSelfTest(void);
static void Ps1_NpcSegueSelfTest(void);
static void Ps1_VozSelfTest(void);
static void Ps1_SyncSelfTest(void);
static void Ps1_ZoneSelfTest(void);
static void Ps1_DebugMenuSelfTest(void);
#ifdef PS1_SELFTEST_GAMEPLAY
static void Ps1_DebugVisSelfTest(void); /* F3: o arame e a VRAM lidos da tela */
#endif
static void Ps1_LangSelfTest(void);
static void Ps1_TensionSelfTest(void);
static void Ps1_PerfBarSelfTest(void);
#endif

#if defined(PS1_SELFTEST_GAMEPLAY) || defined(PS1_SELFTEST_MC)
static void __attribute__((noinline, optimize("Os"))) Ps1_SkySelfTest(void);
#endif

#if defined(PS1_HOTRELOAD) && defined(PS1_SELFTEST_GAMEPLAY)
static void Ps1_HotReloadSelfTest(void);
#endif

#ifdef PS1_SELFTEST_CAPTURA
static void Ps1_CapturaSelfTest(void);
#endif

#ifdef PS1_SELFTEST_MC
static void Ps1_McSelfTest(void);
static void Ps1_DiarioSelfTest(void);
#endif

#if defined(PS1_SELFTEST_GAMEPLAY) && SCREEN_WIDTH_COUNT > 1
static void Ps1_ResolutionSelfTest(uint32_t frame);
#endif

#endif /* MAIN_AUTOTESTES_H */
