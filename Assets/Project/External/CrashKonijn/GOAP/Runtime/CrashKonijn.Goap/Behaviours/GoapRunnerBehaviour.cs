using System;
using System.Collections.Generic;
using System.Linq;
using CrashKonijn.Goap.Classes;
using CrashKonijn.Goap.Configs.Interfaces;
using CrashKonijn.Goap.Interfaces;
using CrashKonijn.Goap.Resolver.Models;
using UnityEngine;

namespace CrashKonijn.Goap.Behaviours
{
    [DefaultExecutionOrder(-100)]
    public class GoapRunnerBehaviour : MonoBehaviour, IGoapRunner
    {
        private Classes.Runners.GoapRunner runner;

        public float RunTime => this.runner.RunTime;
        public float CompleteTime => this.runner.CompleteTime;
        public int RunCount { get; private set; }

        public GoapConfigInitializerBase configInitializer;

        [Obsolete("'setConfigFactories' is deprecated, please use 'goapSetConfigFactories' instead.   Exact same functionality, name changed to mitigate confusion with the word 'set' which could have many meanings.")]
        [Header("Obsolete: please use 'GoapSetConfigFactories'")]
        public List<GoapSetFactoryBase> setConfigFactories = new();

        public List<GoapSetFactoryBase> goapSetConfigFactories = new();

        private GoapConfig config;
        private bool isInitialized = false;

        private void Awake()
        {
            this.Initialize();
        }

        public void Register(IGoapSet goapSet) => this.runner.Register(goapSet);
        
        public void Register(IGoapSetConfig goapSetConfig) => this.runner.Register(new GoapSetFactory(this.config).Create(goapSetConfig));

        private void Update()
        {
            this.RunCount = this.runner.QueueCount;
            this.runner.Run();
        }

        private void LateUpdate()
        {
            this.runner.Complete();
        }
        
        private void OnDestroy()
        {
            this.runner.Dispose();
        }

        private void Initialize()
        {
            if (this.isInitialized)
                return;
            
            this.config = GoapConfig.Default;
            this.runner = new Classes.Runners.GoapRunner();

            if (this.configInitializer == null)
            {
                this.configInitializer = this.GetComponent<GoapConfigInitializerBase>();
                if (this.configInitializer != null)
                {
                    // As with factory references, entering Play Mode without a scene reload can
                    // leave the serialized component reference stale after a script recompile.
                    Debug.LogWarning(
                        $"GoapRunnerBehaviour restored its stale config initializer from '{this.configInitializer.GetType().Name}'.",
                        this);
                }
            }
            
            if (this.configInitializer != null)
                this.configInitializer.InitConfig(this.config);
            
            this.CreateGoapSets();
            
            this.isInitialized = true;
        }

        private void CreateGoapSets()
        {
#pragma warning disable CS0618
            if (this.setConfigFactories.Any())
            {
                Debug.LogError("setConfigFactory is obsolete. Please move its data to the goapSetConfigFactories using the editor.");
                this.goapSetConfigFactories.AddRange(this.setConfigFactories);
            }
#pragma warning restore CS0618
            
            var goapSetFactory = new GoapSetFactory(this.config);

            for (var i = 0; i < this.goapSetConfigFactories.Count; i++)
            {
                var factory = this.goapSetConfigFactories[i];
                if (factory == null)
                {
                    factory = this.FindAttachedFactoryNotAlreadyConfigured();
                    if (factory == null)
                    {
                        Debug.LogError(
                            $"GoapRunnerBehaviour has a missing GOAP set factory at index {i} and no replacement factory is attached.",
                            this);
                        continue;
                    }

                    // Unity can leave stale component references behind when entering Play Mode
                    // without reloading the scene after scripts have recompiled. The factory is
                    // still attached to this object, so repair the runtime list before creating sets.
                    this.goapSetConfigFactories[i] = factory;
                    Debug.LogWarning(
                        $"GoapRunnerBehaviour restored the stale GOAP set factory at index {i} from '{factory.GetType().Name}'.",
                        this);
                }

                this.Register(goapSetFactory.Create(factory.Create()));
            }
        }

        private GoapSetFactoryBase FindAttachedFactoryNotAlreadyConfigured()
        {
            var attachedFactories = this.GetComponents<GoapSetFactoryBase>();
            foreach (var attachedFactory in attachedFactories)
            {
                if (attachedFactory != null && !this.goapSetConfigFactories.Contains(attachedFactory))
                    return attachedFactory;
            }

            return null;
        }

        public Graph GetGraph(IGoapSet goapSet) => this.runner.GetGraph(goapSet);
        public bool Knows(IGoapSet goapSet) => this.runner.Knows(goapSet);
        public IMonoAgent[] Agents => this.runner.Agents;

        [Obsolete("'Sets' is deprecated, please use 'GoapSets' instead.   Exact same functionality, name changed to mitigate confusion with the word 'set' which could have many meanings.")]
        public IGoapSet[] Sets => this.runner.Sets;

        public IGoapSet[] GoapSets => this.runner.GoapSets;

        [Obsolete("'GetSet' is deprecated, please use 'GoapSets' instead.   Exact same functionality, name changed to mitigate confusion with the word 'set' which could have many meanings.")]
        public IGoapSet GetSet(string id)
        {
            this.Initialize();
            
            return this.runner.GetSet(id);
        }

        public IGoapSet GetGoapSet(string id)
        {
            this.Initialize();
            
            return this.runner.GetGoapSet(id);
        }
    }
}
