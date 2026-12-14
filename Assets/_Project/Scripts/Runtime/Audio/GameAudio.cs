using System.Threading.Tasks;
using GTR.Race;
using GTR.Weather;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GTR.Audio
{
    public enum UiSound
    {
        Move,
        Change,
        Confirm,
        Back
    }

    /// <summary>
    /// The game's sound host: one object that lives across scenes and owns the audio listener
    /// (it follows whichever camera is showing), the menu sounds, the music and the rain.
    /// Engine and tyre sounds live on each car (<see cref="CarAudio"/>).
    /// Volumes come from <see cref="GameSession.MusicVolume"/> and <see cref="GameSession.EffectsVolume"/>.
    /// </summary>
    public class GameAudio : MonoBehaviour
    {
        private static GameAudio _instance;
        private static AudioClip[] _ui;

        private AudioSource _uiSource, _rain;
        private readonly AudioSource[] _music = new AudioSource[2];
        private int _musicActive;
        private int _songPlaying = -1, _songWanted = -1;
        private Task<float[]>[] _songJobs;
        private AudioClip[] _songs;
        private WeatherSystem _weather;
        private int _lastBackFrame = -1;

        /// <summary>0..1 from the options.</summary>
        public static float Effects => GameSession.EffectsVolume / 10f;
        public static float Music => GameSession.MusicVolume / 10f;

        /// <summary>Whether sound runs at all (not in batch tests).</summary>
        public static bool Enabled => !Application.isBatchMode && Application.isPlaying;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
            _ui = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot() => Ensure();

        public static GameAudio Ensure()
        {
            if (_instance != null || !Enabled) return _instance;
            var go = new GameObject("Game Audio");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<GameAudio>();
            return _instance;
        }

        /// <summary>Plays a menu sound.</summary>
        public static void Ui(UiSound sound)
        {
            GameAudio host = Ensure();
            if (host == null) return;
            if (sound == UiSound.Back)
            {
                if (host._lastBackFrame == Time.frameCount) return;
                host._lastBackFrame = Time.frameCount;
            }
            _ui ??= MenuSounds.Make();
            host._uiSource.PlayOneShot(_ui[(int)sound], 0.55f * Effects);
        }

        private void Awake()
        {
            gameObject.AddComponent<AudioListener>();

            _uiSource = gameObject.AddComponent<AudioSource>();
            _uiSource.playOnAwake = false;
            _uiSource.spatialBlend = 0f;
            _uiSource.ignoreListenerPause = true;
            _uiSource.priority = 0;

            for (int i = 0; i < 2; i++)
            {
                AudioSource m = gameObject.AddComponent<AudioSource>();
                m.playOnAwake = false;
                m.loop = true;
                m.spatialBlend = 0f;
                m.ignoreListenerPause = true;
                m.priority = 0;
                m.volume = 0f;
                _music[i] = m;
            }

            _rain = gameObject.AddComponent<AudioSource>();
            _rain.playOnAwake = false;
            _rain.loop = true;
            _rain.spatialBlend = 0f;
            _rain.priority = 16;
            _rain.volume = 0f;

            // Songs are composed on worker threads; clips are made on the main thread when ready.
            _songJobs = new Task<float[]>[MusicComposer.SongCount];
            _songs = new AudioClip[MusicComposer.SongCount];
            for (int i = 0; i < _songJobs.Length; i++)
            {
                int song = i;
                _songJobs[i] = Task.Run(() => MusicComposer.Compose(song));
            }

            SceneManager.sceneLoaded += OnSceneLoaded;
            OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (_instance == this) _instance = null;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            // This object carries the only listener; scene cameras' own listeners are switched off.
            foreach (AudioListener l in FindObjectsByType<AudioListener>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (l.gameObject != gameObject) l.enabled = false;
            _weather = null;

            bool menu = scene.name == GameSession.MainMenuScene;
            _songWanted = menu ? MusicComposer.MenuSong : GameSession.RaceMusic ? MusicComposer.RaceSong(Random.Range(0, 1000)) : -1;
        }

        private void LateUpdate()
        {
            Camera cam = Camera.main;
            if (cam != null) transform.SetPositionAndRotation(cam.transform.position, cam.transform.rotation);

            // A stopped game clock (pause menu, paused replay, photo mode) pauses the world's sounds.
            AudioListener.pause = Time.timeScale <= 0f;
            AudioListener.volume = 1f;

            UpdateMusic();
            UpdateRain();
        }

        private void UpdateMusic()
        {
            for (int i = 0; i < _songs.Length; i++)
            {
                if (_songs[i] != null || _songJobs[i] == null || !_songJobs[i].IsCompleted) continue;
                if (_songJobs[i].Status == TaskStatus.RanToCompletion)
                    _songs[i] = Synth.Clip(MusicComposer.Title(i), _songJobs[i].Result);
                else
                    Debug.LogWarning($"GTR: composing song {i} failed: {_songJobs[i].Exception?.GetBaseException().Message}");
                _songJobs[i] = null;
            }

            if (_songWanted != _songPlaying && (_songWanted < 0 || _songs[_songWanted] != null))
            {
                _musicActive = 1 - _musicActive;
                _songPlaying = _songWanted;
                if (_songPlaying >= 0)
                {
                    _music[_musicActive].clip = _songs[_songPlaying];
                    _music[_musicActive].volume = 0f;
                    _music[_musicActive].Play();
                }
            }

            float dt = Time.unscaledDeltaTime;
            float target = Music * (_songPlaying == MusicComposer.MenuSong ? 0.55f : 0.38f);
            for (int i = 0; i < 2; i++)
            {
                AudioSource m = _music[i];
                float want = i == _musicActive && _songPlaying >= 0 ? target : 0f;
                m.volume = Mathf.MoveTowards(m.volume, want, dt * 0.6f);
                if (m.volume <= 0f && i != _musicActive && m.isPlaying) m.Stop();
            }
        }

        private void UpdateRain()
        {
            if (_weather == null) _weather = FindAnyObjectByType<WeatherSystem>();
            float rain = _weather != null ? _weather.RainAmount : 0f;
            bool inCar = GTR.Vehicles.CarCockpit.AnyViewed;
            float want = rain > 0.01f ? Effects * Mathf.Lerp(0.12f, 0.45f, rain) * (inCar ? 0.75f : 1f) : 0f;
            if (want > 0f && !_rain.isPlaying)
            {
                if (_rain.clip == null) _rain.clip = Synth.Clip("Rain", MenuSounds.RainLoop());
                _rain.Play();
            }
            _rain.pitch = inCar ? 0.8f : 1f;
            _rain.volume = Mathf.MoveTowards(_rain.volume, want, Time.unscaledDeltaTime * 0.5f);
            if (_rain.volume <= 0f && _rain.isPlaying) _rain.Stop();
        }
    }
}
