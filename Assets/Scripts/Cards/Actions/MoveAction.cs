using System.Collections.Generic;
using Entities;
using Grid;
using NUnit.Framework;
using StateManager;
using Cards.CardEvents;
using Types.Tiles;
using UnityEngine;
using UnityEngine.UI;

namespace Cards.Actions
{
    public class MoveAction: AbstractAction
    {
        public override string Icon
        {
            get
            {
                return "footsteps";
            }
        }

        public override string ToSimpleText()
        {
            return "<sprite name=footsteps>";
        }

        public string _direction;
        public string Direction { get { return _direction; } set { _direction = value; } }
        public int _distance;
        public int Distance { get { return _distance; } set { _distance = value; } }
        public MoveAction(int baseCost, string color, AbstractEntity entity, string direction, int distance) : base(baseCost, color, entity)
        {
            this._direction = direction;
            this._distance = distance;
        }

        public override List<AbstractCardEvent> Activate(CardPlayContext context)
        {
            return new List<AbstractCardEvent> { new MoveCardEvent(_distance, _direction) };
        }

        public string arrowUUID;

        public override void HoverOn()
        {
            if (!entity) return;

            Vector2Int newCoords = HexGridManager.MoveHex(this.entity.positionRowCol, _direction, _distance);

            // Runs along the hex floor, from the entity's tile.
            arrowUUID = SpriteArrowManager.Instance.CreateArrow(
                SpriteArrowManager.TileCenter(entity.positionRowCol),
                SpriteArrowManager.TileCenter(newCoords),
                SpriteArrowManager.ArrowKind.Move);
        }

        public override void HoverOff()
        {
            SpriteArrowManager.Instance.DestroyArrow(arrowUUID);
        }

        public override string GetText()
        {
            return Distance.ToString();
        }

        public override string GetText(CardActionPreview preview)
        {
            int finalDistance = preview.GetFirstFinalValue(CardPreviewKeys.Distance, Distance);
            return preview.FormatValue("", Distance, finalDistance);
        }

        public override List<RectTransform> UpdateGraphic(GameObject diagram, GameObject tilePrefab, GameObject arrowPrefab)
        {
            GameObject basic = GameObject.Instantiate(tilePrefab, diagram.transform);
            Vector2Int newPosT =
                HexGridManager.MoveHex(new Vector2Int(0, 0), this.Direction, this.Distance);
            Vector2 newPosWorldT = HexGridManager.GetHexCenter(newPosT.x, newPosT.y) * 46.2222f;

            basic.GetComponent<RectTransform>().localPosition = newPosWorldT;
            basic.GetComponent<Image>().color = TileData.tiles["basic"].color.ToColor();

            GameObject move = GameObject.Instantiate(arrowPrefab, diagram.transform);
            move.GetComponent<ArrowController>().SetHeight(40 * this.Distance);
            Vector2Int newPosA =
                HexGridManager.MoveHex(new Vector2Int(0, 0), this.Direction, this.Distance);
            Vector2 newPosWorldA = HexGridManager.GetHexCenter(newPosA.x, newPosA.y);

            float angle = Vector2.SignedAngle(Vector2.up, newPosWorldA);

            move.transform.eulerAngles = new Vector3(0, 0, angle);

            return new List<RectTransform> { basic.GetComponent<RectTransform>(), move.GetComponent<RectTransform>() };
        }

        public override string ToString()
        {
            return "Move " + FixDirection(this._direction) + " " + this._distance;
        }
    }
}
