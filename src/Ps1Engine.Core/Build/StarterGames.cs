using System.Numerics;
using Ps1Engine.Core.Cutscenes;
using Ps1Engine.Core.Director;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;
using Ps1Engine.Core.World;

namespace Ps1Engine.Core.Build;

/// <summary>Modelos do "Novo projeto": a cópia do jogo de referência, ou um jogo pronto para jogar.</summary>
public enum ProjectStarter
{
    /// <summary>Cópia do jogo de referência (Mansão de exemplo, com todos os testes).</summary>
    Referencia,

    /// <summary>Casa fechada: duas salas (sala de estar e corredor), a chave que abre a porta trancada, um inimigo, duas cenas (a dica da chave e a saída), a porta de saída como final e créditos.</summary>
    CasaFechada,

    /// <summary>O jogo 2D (item 51d): a cópia do projects/MeuJogoPS1_2D (o exemplo "Quatro Mundos", uma fase de cada gênero).</summary>
    Jogo2d,
}

/// <summary>
/// Jogos prontos para começar, montados com as mesmas peças do Studio (objetos prontos, formas básicas, texturas,
/// luz da sala e luzes pontuais, salas e portais, roteiro e créditos). O projeto nasce da cópia do jogo de referência
/// (o código do jogo, os personagens, os sons e os controles) e o modelo troca o mundo, o roteiro e os créditos.
/// </summary>
public static class StarterGames
{
    /// <summary>Monta a "Casa fechada" no projeto (que já é uma cópia do jogo de referência).</summary>
    public static void CreateHouse(string projectDir, string referenceDir)
    {
        // o mundo do exemplo sai: cenas e modelos gerados (o build gera os da casa)
        string scenes = Path.Combine(projectDir, "scenes");
        if (Directory.Exists(scenes)) foreach (string f in Directory.GetFiles(scenes, "*.ps1scene.json")) File.Delete(f);
        Directory.CreateDirectory(scenes);
        string models = Path.Combine(projectDir, "assets", "models");
        if (Directory.Exists(models)) foreach (string f in Directory.GetFiles(models, "*.tmd")) File.Delete(f);

        // o inimigo vem do jogo de referência (a "Pessoa estranha" do corredor, com o esqueleto e os clipes)
        List<SceneObject> reference = SceneFile.Load(Path.Combine(referenceDir, "scenes", "sala_2.ps1scene.json"));
        SceneObject enemyRoot = reference.First(o => o.Profile is { Role: CharacterRole.Inimigo } && o.Clips != null);
        List<SceneObject> enemy = CharacterRig.Parts(reference, enemyRoot);

        SceneFile.SaveObjects(LivingRoom(), Path.Combine(scenes, "sala_1.ps1scene.json"));
        SceneFile.SaveObjects(Corridor(enemyRoot, enemy), Path.Combine(scenes, "sala_2.ps1scene.json"));

        var world = new WorldFile
        {
            Title = "Casa fechada",
            Rooms =
            [
                new WorldRoomDef
                {
                    Id = 1, Name = "Sala de estar", Scene = "scenes/sala_1.ps1scene.json", BoundsMin = [-4, -3, -4], BoundsMax = [4, 0, 4],
                    Atmosphere = 0, ReverbMode = 2, CddaTrack = 2,
                    Light = WithPoints(WorldLightDef.Presets.Single(p => p.Name == "Interior quente (lâmpada)").Light,
                        Point("Lâmpada (branca)", [0, -2.4f, 0], 6)),
                    Interactions =
                    [
                        // a chave em cima da mesa (a entidade "Chave" some quando o jogador pega)
                        new WorldInteractionDef { Kind = InteractionKind.Item, ItemId = 1, Lines = ["CHAVE DA PORTA"], ItemObject = "Chave",
                            Min = [1.0f, -2, -2.3f], Max = [2.6f, 0, -0.7f] },
                        new WorldInteractionDef { Lines = ["A CAMA ESTA DESARRUMADA.", "ALGUEM SAIU COM PRESSA."], Min = [-4, -2, -4], Max = [-2.5f, 0, -1.5f] },
                        new WorldInteractionDef { Lines = ["O BARRIL ESTA VAZIO."], Min = [-4, -2, 2.5f], Max = [-2.6f, 0, 4] },
                    ],
                },
                new WorldRoomDef
                {
                    Id = 2, Name = "Corredor", Scene = "scenes/sala_2.ps1scene.json", BoundsMin = [-1.2f, -3, 5], BoundsMax = [1.2f, 0, 15],
                    Atmosphere = 2, FogNear = 4, FogFar = 12, ReverbMode = 2, CddaTrack = 3,
                    Light = WithPoints(WorldLightDef.Presets.Single(p => p.Name == "Noite azulada").Light,
                        Point("Alarme (vermelha)", [0, -2.4f, 14], 5)),
                },
            ],
            Portals =
            [
                // a porta do corredor está trancada: abre com a chave (item 1)
                new WorldPortalDef { From = 1, To = 2, TriggerMin = [-0.6f, -2, 3.6f], TriggerMax = [0.6f, 0, 4.2f], Spawn = [0, 0, 6],
                    RequiresItem = 1, LockedText = "A PORTA ESTA TRANCADA." },
                new WorldPortalDef { From = 2, To = 1, TriggerMin = [-0.6f, -2, 5], TriggerMax = [0.6f, 0, 5.4f], Spawn = [0, 0, 3] },
            ],
        };
        world.Save(WorldFile.PathIn(projectDir));

        new GameFlowDef
        {
            Title = "CASA FECHADA",
            PressStart = "APERTE START",
            Footer = "FEITO COM A VEKTOR ENGINE",
            StartPosition = [0, 0, 0],
            EndingRoom = 2,
            EndingMin = [-0.8f, -2, 13.8f],
            EndingMax = [0.8f, 0, 14.9f],
            EndingLines = ["VOCE ESCAPOU DA CASA.", "", "A PORTA SE FECHOU", "ATRAS DE VOCE.", "", "FIM"],
            EndingSeconds = 5,
            IntroVideo = "ABERTURA", // a abertura da Vektor Studios (vídeo gerado, copiado do jogo de referência)
            SplashImage = SplashImage.GeneratedLogo, // abertura do estúdio: o logo da Vektor Studios e o texto
            SplashLines = ["UM JOGO DE TESTE", "FEITO COM A VEKTOR ENGINE"],
        }.Save(projectDir);

        HouseCutscenes().Save(projectDir); // troca as cenas do jogo de referência (que eram da Avenida)
        HouseMusic(projectDir); // as músicas e os sustos da casa (a referência tem 4 salas; a casa, 2)

        var credits = new Ps1CreditsDirectorState
        {
            TextRaw = "# CASA FECHADA\n*um jogo de teste feito com a Vektor Engine\n\n## DIRECAO E ROTEIRO\nSamuel Lucas\n\n## CENARIO\nObjetos prontos do Studio\n\n" +
                      "## MOTOR\nVektor Engine + PSn00bSDK\n\n## OBRIGADO POR JOGAR\n*(C) 2026",
            AudioType = CreditsAudioType.CdDaTrack,
            CdDaTrackNumber = 2,
        };
        Ps1CreditsDirectorService.ParseRawTextToLines(credits);
        if (!Ps1CreditsDirectorService.BakeCreditsToProject(credits, projectDir))
        {
            throw new IOException("créditos da Casa fechada não gravados");
        }
    }

    /// <summary>
    /// As cenas da casa: a dica (o jogador chega à porta trancada e a câmera mostra a chave em cima da mesa) e a saída
    /// (antes do final: o jogador anda até a porta do fim do corredor e a tela escurece).
    /// </summary>
    public static CutscenesFile HouseCutscenes() => new()
    {
        Cutscenes =
        [
            new CutsceneDef
            {
                Id = "DICA", Name = "A chave na mesa", Room = 1, Trigger = CutsceneTrigger.Area,
                AreaMin = [-1, -2, 2.6f], AreaMax = [1, 0, 3.5f], Once = true, Skippable = true, Letterbox = true, Duration = 4.5f,
                Camera =
                [
                    new CameraKey { Time = 0, Position = [0, -1.7f, 1.4f], Yaw = 0, Pitch = -6, Ease = CutsceneEase.Suave },
                    new CameraKey { Time = 1.6f, Position = [0, -1.7f, 1.6f], Yaw = 0, Pitch = -6, Ease = CutsceneEase.Suave },
                    new CameraKey { Time = 3, Position = [0.2f, -1.7f, 1.6f], Yaw = 152.7f, Pitch = -14.8f, Ease = CutsceneEase.Suave },
                    new CameraKey { Time = 4.5f, Position = [0.4f, -1.6f, 1.2f], Yaw = 150, Pitch = -16 },
                ],
                Texts =
                [
                    new TextClip { Start = 0.3f, End = 1.9f, Lines = ["A PORTA ESTA TRANCADA."] },
                    new TextClip { Start = 2.4f, End = 4.4f, Lines = ["AQUELA CHAVE EM CIMA", "DA MESA..."] },
                ],
                Sounds = [new SoundCue { Time = 0.2f, Sound = "PORTA" }],
            },
            new CutsceneDef
            {
                Id = "SAIDA", Name = "Saindo da casa", Room = 2, Trigger = CutsceneTrigger.AntesDoFinal,
                AreaMin = [-1, -2, -1], AreaMax = [1, 0, 1], Once = true, Skippable = true, Letterbox = true, Duration = 4,
                Camera =
                [
                    new CameraKey { Time = 0, Position = [0.7f, -1.8f, 10.5f], Yaw = -4, Pitch = -8, Ease = CutsceneEase.Suave },
                    new CameraKey { Time = 4, Position = [0.4f, -1.7f, 12.5f], Yaw = -2, Pitch = -4 },
                ],
                Actor =
                [
                    new ActorKey { Time = 0, Position = [0, 0, 13.4f], Yaw = 0, Clip = "andar" },
                    new ActorKey { Time = 2.2f, Position = [0, 0, 14.7f], Yaw = 0, Clip = "parado" },
                ],
                Texts = [new TextClip { Start = 0.3f, End = 2.4f, Lines = ["A PORTA DA RUA!"] }],
                Sounds = [new SoundCue { Time = 2.3f, Sound = "PORTA" }],
                Fades = [new FadeClip { Start = 2.8f, End = 4, Kind = FadeKind.ParaPreto }],
            },
        ],
    };

    private static PointLightDef Point(string preset, float[] at, float radius)
    {
        PointLightDef p = PointLightDef.Presets.Single(x => x.Name == preset).Light.Clone();
        p.Position = at;
        p.Radius = radius;
        return p;
    }

    private static WorldLightDef WithPoints(WorldLightDef light, params PointLightDef[] points)
    {
        WorldLightDef l = light.Clone();
        l.Points = [.. points];
        return l;
    }

    private static SceneObject Obj(string name, SceneMesh mesh, Vector3 pos, Vector3 scale, string? texture = null, float tile = 2, float yaw = 0,
        float pitch = 0, ObjectKind kind = ObjectKind.Scenery) => new()
    {
        Name = name, Mesh = mesh, Position = pos, Scale = scale, RotationDegrees = new Vector3(pitch, yaw, 0), Kind = kind,
        Texture = texture != null ? new ObjectTexture(texture, tile) : null,
    };

    private static SceneMesh Colored(SceneMesh m, byte r, byte g, byte b)
    {
        for (int i = 0; i < m.Triangles.Count; i++)
        {
            MeshTriangle t = m.Triangles[i];
            m.Triangles[i] = new MeshTriangle(t.I0, t.I1, t.I2, r, g, b);
        }
        return m;
    }

    private static SceneObject Prop(string name, Vector3 pos, float yaw = 0, string? texture = null) =>
        Obj(name, Props.Create(name), pos, Vector3.One, texture, 1, yaw);

    /// <summary>Parede (caixa) de x0 a x1 / z0 a z1 no chão, de altura h a partir de y0 (Y para baixo).</summary>
    private static SceneObject Wall(string name, float x0, float x1, float z0, float z1, float y0 = 0, float h = 2.8f) =>
        Obj(name, Colored(Primitives.Cube(2), 170, 150, 130), new Vector3((x0 + x1) / 2, y0 - h / 2, (z0 + z1) / 2),
            new Vector3((x1 - x0) / 2, h / 2, (z1 - z0) / 2), "tijo");

    private static IEnumerable<SceneObject> FloorAndCeiling(string floorTex, Vector3 center, float halfX, float halfZ)
    {
        yield return Obj("Piso", Colored(Primitives.Plane(2), 150, 120, 90), center, new Vector3(halfX, 1, halfZ), floorTex, 2);
        // teto: o plano virado para baixo, a 2,8 m
        yield return Obj("Teto", Colored(Primitives.Plane(2), 120, 115, 110), center + new Vector3(0, -2.8f, 0), new Vector3(halfX, 1, halfZ), pitch: 180);
    }

    /// <summary>Sala de estar (8 x 8 m, fechada), com a porta para o corredor no lado +Z.</summary>
    private static List<SceneObject> LivingRoom()
    {
        var o = new List<SceneObject>();
        o.AddRange(FloorAndCeiling("made", Vector3.Zero, 4, 4));
        o.Add(Wall("Parede oeste", -4.2f, -4, -4.2f, 4.2f));
        o.Add(Wall("Parede leste", 4, 4.2f, -4.2f, 4.2f));
        o.Add(Wall("Parede sul", -4.2f, 4.2f, -4.2f, -4));
        o.Add(Wall("Parede norte E", -4.2f, -0.6f, 4, 4.2f));
        o.Add(Wall("Parede norte D", 0.6f, 4.2f, 4, 4.2f));
        o.Add(Wall("Parede sobre a porta", -0.6f, 0.6f, 4, 4.2f, -2.1f, 0.7f));
        o.Add(Prop("Mesa", new Vector3(1.8f, 0, -1.5f), texture: "made"));
        // a chave (entidade: some quando o jogador pega o item 1), dourada, em cima da mesa (tampo a 0,75 m)
        o.Add(Obj("Chave", Colored(Primitives.Cube(2), 230, 190, 60), new Vector3(1.8f, -0.78f, -1.5f), new Vector3(0.12f, 0.03f, 0.05f), kind: ObjectKind.Entity));
        o.Add(Prop("Cadeira", new Vector3(1.8f, 0, -0.85f), yaw: 180));
        o.Add(Prop("Cadeira", new Vector3(1.8f, 0, -2.15f)));
        o.Add(Prop("Cama", new Vector3(-3.3f, 0, -2.8f)));
        o.Add(Prop("Caixa", new Vector3(3.3f, 0, 3.3f), texture: "made"));
        o.Add(Prop("Barril", new Vector3(-3.3f, 0, 3.2f)));
        // câmera fixa no canto (estilo Resident Evil), olhando para a sala e a porta
        o.Add(Obj("Camera", Primitives.CameraGlyph(), new Vector3(-3.5f, -2.3f, -3.5f), Vector3.One, yaw: 40, pitch: -22, kind: ObjectKind.Camera));
        return o;
    }

    /// <summary>Corredor (2,4 x 10 m), com a porta de saída (o final) no fim e um inimigo no meio.</summary>
    private static List<SceneObject> Corridor(SceneObject enemyRoot, List<SceneObject> enemy)
    {
        var o = new List<SceneObject>();
        o.AddRange(FloorAndCeiling("conc", new Vector3(0, 0, 10), 1.2f, 5));
        o.Add(Wall("Parede oeste", -1.4f, -1.2f, 4.8f, 15.2f));
        o.Add(Wall("Parede leste", 1.2f, 1.4f, 4.8f, 15.2f));
        o.Add(Wall("Parede da entrada E", -1.4f, -0.6f, 4.8f, 5));
        o.Add(Wall("Parede da entrada D", 0.6f, 1.4f, 4.8f, 5));
        o.Add(Wall("Sobre a entrada", -0.6f, 0.6f, 4.8f, 5, -2.1f, 0.7f));
        o.Add(Wall("Parede do fundo E", -1.4f, -0.6f, 15, 15.2f));
        o.Add(Wall("Parede do fundo D", 0.6f, 1.4f, 15, 15.2f));
        o.Add(Wall("Sobre a saída", -0.6f, 0.6f, 15, 15.2f, -2.1f, 0.7f));
        o.Add(Prop("Porta", new Vector3(0, 0, 15.05f), texture: "made")); // a porta de saída
        o.Add(Prop("Caixa", new Vector3(0.7f, 0, 8), texture: "made"));
        // o inimigo, de frente para quem entra
        foreach (SceneObject part in enemy)
        {
            SceneObject c = part.CloneWithSameId();
            if (part.Id == enemyRoot.Id)
            {
                c.Position = new Vector3(-0.3f, 0, 11);
                c.RotationDegrees = new Vector3(0, 180, 0);
            }
            o.Add(c);
        }
        o.Add(Obj("Camera", Primitives.CameraGlyph(), new Vector3(0, -2.3f, 5.3f), Vector3.One, pitch: -14, kind: ObjectKind.Camera));
        return o;
    }

    /// <summary>
    /// Músicas da casa: a sala de estar com o relógio, o corredor com a respiração noturna; trovões com relâmpago na
    /// sala (a chuva lá fora), o sino no meio do corredor, a caixinha de música e os passos molhados. Tira o que era da
    /// rua e da avenida do jogo de referência (menos faixas no CD).
    /// </summary>
    private static void HouseMusic(string projectDir)
    {
        if (!File.Exists(Audio.MusicFile.PathIn(projectDir))) return;
        Audio.MusicFile m = Audio.MusicFile.Load(projectDir);
        m.Tracks.RemoveAll(t => t.Id == "CIDADE");
        m.Format = Audio.MusicFormat.CdDa; // a casa testa as faixas de áudio do CD; o jogo de referência, o XA
        m.Rooms = new()
        {
            [1] = new Audio.RoomMusicDef { Music = "HALL", Ambience = "audio/ambientes/clock_room.wav", AmbienceVolume = 45 },
            [2] = new Audio.RoomMusicDef { Music = "CORRED", Ambience = "audio/ambientes/night_respiration.wav", AmbienceVolume = 50, Volume = 80 }, // corredor apertado: mais baixo
        };
        m.Scares =
        [
            new Audio.ScareDef { Id = "TROVAO", Name = "Trovão lá fora (sala de estar)", Source = "audio/sustos/trovao_forte_03.wav", Room = 1, MinSeconds = 20, MaxSeconds = 50, Chance = 70, Volume = 95, Clip = 4, Rate = 11025, Flash = true },
            new Audio.ScareDef { Id = "CAIXA", Name = "Caixinha de música", Source = "audio/sustos/haunted_music_box.wav", Room = 1, Kind = Audio.ScareKind.AoEntrar, MinSeconds = 8, MaxSeconds = 15, Chance = 60, Volume = 80, Clip = 4, Rate = 11025 },
            new Audio.ScareDef { Id = "SINO", Name = "Sino fantasma no meio do corredor", Source = "audio/sustos/ghost_in_a_bell.wav", Room = 2, Kind = Audio.ScareKind.Area, Min = [-1.2f, -3, 9], Max = [1.2f, 0, 11], Once = true, Volume = 90, Clip = 4, Rate = 11025 },
            new Audio.ScareDef { Id = "CAMA", Name = "Rangido ao examinar a cama", Source = "audio/sustos/factory1_scree.wav", Room = 1, Kind = Audio.ScareKind.AoExaminar, Min = [-4.55f, -2, -4.55f], Max = [-1.95f, 0, -0.95f], Once = true, Volume = 90, Clip = 2.5, Rate = 22050 },
            new Audio.ScareDef { Id = "PASSOS", Name = "Passo molhado atrás do jogador", Source = "audio/sustos/wet_step.wav", Room = 2, MinSeconds = 20, MaxSeconds = 50, Chance = 50, Volume = 85, Clip = 1.7, Rate = 22050 },
        ];
        m.Save(projectDir);
        foreach (string unused in new[] { "audio/musicas/dead_city_ambience.mp3", "audio/ambientes/rain-street-01.wav", "audio/sustos/trovao_forte_05.wav" })
        {
            string p = Path.Combine(projectDir, unused);
            if (File.Exists(p)) File.Delete(p);
        }
    }
}
