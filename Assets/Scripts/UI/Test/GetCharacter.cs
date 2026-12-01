using Game.Characters;
using Sirenix.OdinInspector;
using UnityEngine;

public class GetCharacter : MonoBehaviour
{
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        
    }

    [Button]
    public void Get_Character(string unitId)
    {
        PlayerRuntime runtime = PlayerRuntime.Instance;

        if (runtime == null || !runtime.IsReady)
        {
            Debug.LogWarning("玩家数据尚未初始化。");
            return;
        }

        if (runtime.Characters.Owns(unitId))
        {
            Debug.Log("已经拥有角色：" + unitId);
            return;
        }

        var request = new CharacterRequest
        {
            operation = CharacterOperation.Acquire,
            unitId = unitId
        };

        // 第一步：在数据副本上检查并预演，不修改真实进度。
        CharacterPreview preview = runtime.Characters.Preview(request);

        if (!preview.Success)
        {
            Debug.LogWarning("获取角色失败：" + preview.Message);
            return;
        }

        // 第二步：重新校验并提交；保存成功后才更新真实进度。
        if (!runtime.Characters.TryCommit(preview, out string reason))
        {
            Debug.LogWarning("提交失败：" + reason);
            return;
        }

        Debug.Log("已获得角色：" + unitId);
    }
}
