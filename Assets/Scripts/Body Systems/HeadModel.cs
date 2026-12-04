using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class HeadModel : SystemModel
{
	public int health;

	public delegate void HeadEventHandler();
	public event HeadEventHandler RaiseDeath;

	public HeadModel(int currentLvl) : base(currentLvl)
	{
		health = currentLvl * 10;
	}

	public override void Damage(int amount)
	{
		base.DamageHealth(amount);

		if (health <= 0)
		{
			RaiseDeath?.Invoke();
		}
	}

	public override void DamageHealth(float amount)
	{
		currentHealth = Mathf.Clamp(currentHealth - amount, 0, currentHealth);
		if (currentHealth <= 0)
		{
			RaiseDeath?.Invoke();
		}
	}


	public override void Repair(int amount)
	{
		health = Mathf.Clamp(health + amount, 0, getMaxHealth());
	}

	public override void SetNameAndMaxLevel()
	{
		name = BodyInfo.systemID.Head;
		maxLevel = 5;
	}

	public override void ResetForPoolReuse()
	{
		base.ResetForPoolReuse();
		health = StartingLevel * 10;
	}

	protected override void InitCommands()
	{
	}

	public int getMaxHealth()
	{
		return currentLevel * 4;
	}
}
