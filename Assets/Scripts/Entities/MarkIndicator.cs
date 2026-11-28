using UnityEngine;

namespace Entities
{
    public class MarkIndicator : MonoBehaviour
    {
        [SerializeField] private GameObject targetImage;

        private void Awake()
        {
            SetMarked(false);
        }

        public void SetMarked(bool marked)
        {
            if (targetImage != null)
                targetImage.SetActive(marked);
        }
    }
}
